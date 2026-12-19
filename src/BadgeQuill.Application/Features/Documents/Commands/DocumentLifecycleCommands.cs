using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Documents.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Text;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Documents.Commands;

public sealed record CreateDocumentCommand(
    Guid TemplateId,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    DateTime? ExpiresAtUtc,
    string? MetadataJson,
    bool SaveAsDraft = false,
    string? ClientIp = null) : IRequest<DocumentDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class CreateDocumentCommandValidator : AbstractValidator<CreateDocumentCommand>
{
    public CreateDocumentCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MinimumLength(2).MaximumLength(300);
        RuleFor(x => x.RecipientName).NotEmpty().MinimumLength(2).MaximumLength(250);
        RuleFor(x => x.RecipientEmail).EmailAddress().MaximumLength(320).When(x => !string.IsNullOrWhiteSpace(x.RecipientEmail));
        RuleFor(x => x.MetadataJson)
            .Must(IsValidJsonObject)
            .When(x => !string.IsNullOrWhiteSpace(x.MetadataJson))
            .WithMessage("MetadataJson must be a valid JSON object.");
    }

    private static bool IsValidJsonObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return true;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch
        {
            return false;
        }
    }
}

public sealed class CreateDocumentCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCodeGenerator codeGenerator,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions,
    IWebhookEventEnqueuer? webhookEnqueuer = null)
    : IRequestHandler<CreateDocumentCommand, DocumentDetailDto>
{
    public async Task<DocumentDetailDto> Handle(CreateDocumentCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var userId = tenantContext.UserId!.Value;
        var callerRole = Enum.Parse<UserRole>(tenantContext.Role!, ignoreCase: true);

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        var template = await dbContext.DocumentTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId && t.IsActive, cancellationToken)
            ?? throw new NotFoundAppException("Active template not found.");

        var latestVersion = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == template.Id)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Template version not found.");

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        DateTime? resolvedExpiry = request.ExpiresAtUtc.HasValue
            ? DateTimePrecision.TruncateToMicroseconds(request.ExpiresAtUtc.Value)
            : template.DefaultValidityDays.HasValue
                ? now.AddDays(template.DefaultValidityDays.Value)
                : null;

        if (resolvedExpiry.HasValue && resolvedExpiry.Value <= now)
        {
            throw new ValidationAppException(nameof(request.ExpiresAtUtc), "Expiration date must be in the future.");
        }

        var normalizedMetadata = CanonicalPayloadBuilder.NormalizeMetadataJson(request.MetadataJson);
        var documentCode = codeGenerator.GenerateDocumentCode(now.Year);

        DocumentStatus status;
        if (request.SaveAsDraft)
        {
            status = DocumentStatus.Draft;
        }
        else if (org.RequireApprovalWorkflow && callerRole == UserRole.Issuer)
        {
            status = DocumentStatus.PendingApproval;
        }
        else
        {
            status = DocumentStatus.Issued;
        }

        var document = new IssuedDocument
        {
            OrganizationId = orgId,
            TemplateVersionId = latestVersion.Id,
            CreatedByUserId = userId,
            ApprovedByUserId = status == DocumentStatus.Issued ? userId : null,
            DocumentCode = documentCode,
            Category = template.Category,
            Title = TextNormalizer.NormalizeUnicode(request.Title),
            RecipientName = TextNormalizer.NormalizeUnicode(request.RecipientName),
            RecipientEmail = string.IsNullOrWhiteSpace(request.RecipientEmail) ? null : request.RecipientEmail.Trim(),
            IssuedAtUtc = status == DocumentStatus.Issued ? now : null,
            ExpiresAtUtc = resolvedExpiry,
            Status = status,
            MetadataJson = normalizedMetadata
        };

        if (status == DocumentStatus.Issued)
        {
            cryptoService.SignIssuedDocument(document, org);
        }

        dbContext.IssuedDocuments.Add(document);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = userId,
            Action = status == DocumentStatus.Issued ? "DocumentIssued" : "DocumentCreated",
            EntityType = nameof(IssuedDocument),
            EntityId = document.Id.ToString(),
            DetailsJson = $$"""{"documentCode":"{{document.DocumentCode}}","status":"{{status}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        if (status == DocumentStatus.Issued && webhookEnqueuer is not null)
        {
            await webhookEnqueuer.EnqueueEventAsync(
                orgId,
                WebhookEventTypes.DocumentIssued,
                new
                {
                    documentId = document.Id,
                    documentCode = document.DocumentCode,
                    title = document.Title,
                    recipientName = document.RecipientName,
                    category = document.Category.ToString(),
                    issuedAtUtc = document.IssuedAtUtc,
                    expiresAtUtc = document.ExpiresAtUtc
                },
                cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapDetail(document, null, null, brandOptions.Value);
    }

    internal static DocumentDetailDto MapDetail(
        IssuedDocument doc,
        string? renewedFromCode,
        string? supersededByCode,
        BrandOptions brandOptions) => new(
        doc.Id,
        doc.TemplateVersionId,
        doc.BatchId,
        doc.RenewedFromDocumentId,
        renewedFromCode,
        supersededByCode,
        doc.DocumentCode,
        doc.Category.ToString(),
        doc.Title,
        doc.RecipientName,
        doc.RecipientEmail,
        doc.Status.ToString(),
        doc.IssuedAtUtc,
        doc.ExpiresAtUtc,
        doc.RejectionReason,
        doc.RevokedAtUtc,
        doc.RevocationReason,
        doc.MetadataJson,
        doc.SigningKeyId,
        doc.PayloadSha256,
        doc.IsPublicInWallet,
        HumanVerificationCount: 0,
        VerifyUrl: $"{brandOptions.VerifyBaseUrl.TrimEnd('/')}/{doc.DocumentCode}",
        doc.CreatedAtUtc,
        doc.UpdatedAtUtc);
}

public sealed record ApproveDocumentCommand(Guid DocumentId, string? ClientIp = null)
    : IRequest<DocumentDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver];
    public bool RequireOrganizationContext => true;
}

public sealed class ApproveDocumentCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions,
    IWebhookEventEnqueuer? webhookEnqueuer = null)
    : IRequestHandler<ApproveDocumentCommand, DocumentDetailDto>
{
    public async Task<DocumentDetailDto> Handle(ApproveDocumentCommand request, CancellationToken cancellationToken)
    {
        var userId = tenantContext.UserId!.Value;
        var callerRole = Enum.Parse<UserRole>(tenantContext.Role!, ignoreCase: true);

        var doc = await dbContext.IssuedDocuments
            .Include(d => d.Organization)
            .Include(d => d.RenewedFromDocument)
            .FirstOrDefaultAsync(d => d.Id == request.DocumentId, cancellationToken)
            ?? throw new NotFoundAppException("Document not found.");

        if (doc.Status is not (DocumentStatus.PendingApproval or DocumentStatus.Draft))
        {
            throw new ConflictAppException(
                $"Only Draft or PendingApproval documents can be approved (current status: {doc.Status}).",
                "invalid_document_state");
        }

        // Maker-Checker Segregation of Duties
        if (doc.Organization.RequireApprovalWorkflow &&
            doc.CreatedByUserId == userId &&
            callerRole != UserRole.OrgAdmin)
        {
            throw new ForbiddenAppException(
                "Maker-Checker policy prohibits approving a document that you created.",
                "maker_checker_violation");
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        doc.Status = DocumentStatus.Issued;
        doc.IssuedAtUtc = now;
        doc.ApprovedByUserId = userId;
        doc.RejectionReason = null;

        cryptoService.SignIssuedDocument(doc, doc.Organization);

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = doc.OrganizationId,
            UserId = userId,
            Action = "DocumentApprovedAndIssued",
            EntityType = nameof(IssuedDocument),
            EntityId = doc.Id.ToString(),
            DetailsJson = $$"""{"documentCode":"{{doc.DocumentCode}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        if (webhookEnqueuer is not null)
        {
            await webhookEnqueuer.EnqueueEventAsync(
                doc.OrganizationId,
                WebhookEventTypes.DocumentIssued,
                new
                {
                    documentId = doc.Id,
                    documentCode = doc.DocumentCode,
                    title = doc.Title,
                    recipientName = doc.RecipientName,
                    issuedAtUtc = doc.IssuedAtUtc,
                    expiresAtUtc = doc.ExpiresAtUtc
                },
                cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return CreateDocumentCommandHandler.MapDetail(doc, doc.RenewedFromDocument?.DocumentCode, null, brandOptions.Value);
    }
}

public sealed record RejectDocumentCommand(Guid DocumentId, string Reason, string? ClientIp = null)
    : IRequest<DocumentDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver];
    public bool RequireOrganizationContext => true;
}

public sealed class RejectDocumentCommandValidator : AbstractValidator<RejectDocumentCommand>
{
    public RejectDocumentCommandValidator()
    {
        RuleFor(x => x.DocumentId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(5).MaximumLength(1000);
    }
}

public sealed class RejectDocumentCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IIpHashService ipHashService,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<RejectDocumentCommand, DocumentDetailDto>
{
    public async Task<DocumentDetailDto> Handle(RejectDocumentCommand request, CancellationToken cancellationToken)
    {
        var userId = tenantContext.UserId!.Value;

        var doc = await dbContext.IssuedDocuments
            .Include(d => d.RenewedFromDocument)
            .FirstOrDefaultAsync(d => d.Id == request.DocumentId, cancellationToken)
            ?? throw new NotFoundAppException("Document not found.");

        if (doc.Status != DocumentStatus.PendingApproval)
        {
            throw new ConflictAppException(
                $"Only PendingApproval documents can be rejected (current status: {doc.Status}).",
                "invalid_document_state");
        }

        doc.Status = DocumentStatus.Rejected;
        doc.RejectionReason = TextNormalizer.NormalizeUnicode(request.Reason);

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = doc.OrganizationId,
            UserId = userId,
            Action = "DocumentRejected",
            EntityType = nameof(IssuedDocument),
            EntityId = doc.Id.ToString(),
            DetailsJson = $$"""{"documentCode":"{{doc.DocumentCode}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return CreateDocumentCommandHandler.MapDetail(doc, doc.RenewedFromDocument?.DocumentCode, null, brandOptions.Value);
    }
}

public sealed record RevokeDocumentCommand(Guid DocumentId, string Reason, string? ClientIp = null)
    : IRequest<DocumentDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver];
    public bool RequireOrganizationContext => true;
}

public sealed class RevokeDocumentCommandValidator : AbstractValidator<RevokeDocumentCommand>
{
    public RevokeDocumentCommandValidator()
    {
        RuleFor(x => x.DocumentId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MinimumLength(5).MaximumLength(1000);
    }
}

public sealed class RevokeDocumentCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions,
    IWebhookEventEnqueuer? webhookEnqueuer = null)
    : IRequestHandler<RevokeDocumentCommand, DocumentDetailDto>
{
    public async Task<DocumentDetailDto> Handle(RevokeDocumentCommand request, CancellationToken cancellationToken)
    {
        var userId = tenantContext.UserId!.Value;

        var doc = await dbContext.IssuedDocuments
            .Include(d => d.RenewedFromDocument)
            .FirstOrDefaultAsync(d => d.Id == request.DocumentId, cancellationToken)
            ?? throw new NotFoundAppException("Document not found.");

        if (doc.Status != DocumentStatus.Issued)
        {
            throw new ConflictAppException(
                $"Only Issued documents can be revoked (current status: {doc.Status}).",
                "invalid_document_state");
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        doc.Status = DocumentStatus.Revoked;
        doc.RevokedAtUtc = now;
        doc.RevokedByUserId = userId;
        doc.RevocationReason = TextNormalizer.NormalizeUnicode(request.Reason);

        // Recompute StatusSignature so live verification recognizes legitimate revocation vs SQL tampering
        doc.StatusSignature = cryptoService.ComputeStatusSignature(doc);

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = doc.OrganizationId,
            UserId = userId,
            Action = "DocumentRevoked",
            EntityType = nameof(IssuedDocument),
            EntityId = doc.Id.ToString(),
            DetailsJson = $$"""{"documentCode":"{{doc.DocumentCode}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        if (webhookEnqueuer is not null)
        {
            await webhookEnqueuer.EnqueueEventAsync(
                doc.OrganizationId,
                WebhookEventTypes.DocumentRevoked,
                new
                {
                    documentId = doc.Id,
                    documentCode = doc.DocumentCode,
                    revokedAtUtc = doc.RevokedAtUtc,
                    revocationReason = doc.RevocationReason
                },
                cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return CreateDocumentCommandHandler.MapDetail(doc, doc.RenewedFromDocument?.DocumentCode, null, brandOptions.Value);
    }
}

public sealed record RenewDocumentCommand(
    Guid SourceDocumentId,
    DateTime? NewExpiresAtUtc,
    string? UpdatedTitle = null,
    string? UpdatedMetadataJson = null,
    string? ClientIp = null) : IRequest<DocumentDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class RenewDocumentCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCodeGenerator codeGenerator,
    IDocumentCryptoService cryptoService,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions,
    IWebhookEventEnqueuer? webhookEnqueuer = null)
    : IRequestHandler<RenewDocumentCommand, DocumentDetailDto>
{
    public async Task<DocumentDetailDto> Handle(RenewDocumentCommand request, CancellationToken cancellationToken)
    {
        var userId = tenantContext.UserId!.Value;
        var callerRole = Enum.Parse<UserRole>(tenantContext.Role!, ignoreCase: true);

        var source = await dbContext.IssuedDocuments
            .Include(d => d.Organization)
            .Include(d => d.TemplateVersion)
            .FirstOrDefaultAsync(d => d.Id == request.SourceDocumentId, cancellationToken)
            ?? throw new NotFoundAppException("Source document not found.");

        if (source.Status != DocumentStatus.Issued)
        {
            throw new BusinessRuleAppException(
                "Only Issued (active or expired) documents can be renewed. Revoked or unissued documents cannot be renewed.",
                "renewal_not_allowed");
        }

        // Prefer the latest active version of the template; fall back to source's frozen version
        var latestVersion = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == source.TemplateVersion.TemplateId)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken) ?? source.TemplateVersion;

        var templateDefaultDays = await dbContext.DocumentTemplates
            .AsNoTracking()
            .Where(t => t.Id == source.TemplateVersion.TemplateId)
            .Select(t => t.DefaultValidityDays)
            .FirstOrDefaultAsync(cancellationToken);

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var resolvedExpiry = request.NewExpiresAtUtc.HasValue
            ? DateTimePrecision.TruncateToMicroseconds(request.NewExpiresAtUtc.Value)
            : now.AddDays(templateDefaultDays ?? 365);

        if (resolvedExpiry <= now)
        {
            throw new ValidationAppException(nameof(request.NewExpiresAtUtc), "New expiration date must be in the future.");
        }

        var status = source.Organization.RequireApprovalWorkflow && callerRole == UserRole.Issuer
            ? DocumentStatus.PendingApproval
            : DocumentStatus.Issued;

        var renewed = new IssuedDocument
        {
            OrganizationId = source.OrganizationId,
            TemplateVersionId = latestVersion.Id,
            RenewedFromDocumentId = source.Id,
            CreatedByUserId = userId,
            ApprovedByUserId = status == DocumentStatus.Issued ? userId : null,
            DocumentCode = codeGenerator.GenerateDocumentCode(now.Year),
            Category = source.Category,
            Title = string.IsNullOrWhiteSpace(request.UpdatedTitle)
                ? source.Title
                : TextNormalizer.NormalizeUnicode(request.UpdatedTitle),
            RecipientName = source.RecipientName,
            RecipientEmail = source.RecipientEmail,
            IssuedAtUtc = status == DocumentStatus.Issued ? now : null,
            ExpiresAtUtc = resolvedExpiry,
            Status = status,
            MetadataJson = string.IsNullOrWhiteSpace(request.UpdatedMetadataJson)
                ? source.MetadataJson
                : CanonicalPayloadBuilder.NormalizeMetadataJson(request.UpdatedMetadataJson)
        };

        if (status == DocumentStatus.Issued)
        {
            cryptoService.SignIssuedDocument(renewed, source.Organization);
        }

        dbContext.IssuedDocuments.Add(renewed);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = source.OrganizationId,
            UserId = userId,
            Action = "DocumentRenewed",
            EntityType = nameof(IssuedDocument),
            EntityId = renewed.Id.ToString(),
            DetailsJson = $$"""{"renewedFromCode":"{{source.DocumentCode}}","newCode":"{{renewed.DocumentCode}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        if (status == DocumentStatus.Issued && webhookEnqueuer is not null)
        {
            await webhookEnqueuer.EnqueueEventAsync(
                source.OrganizationId,
                WebhookEventTypes.DocumentRenewed,
                new
                {
                    renewedFromDocumentId = source.Id,
                    renewedFromDocumentCode = source.DocumentCode,
                    newDocumentId = renewed.Id,
                    newDocumentCode = renewed.DocumentCode,
                    expiresAtUtc = renewed.ExpiresAtUtc
                },
                cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return CreateDocumentCommandHandler.MapDetail(renewed, source.DocumentCode, null, brandOptions.Value);
    }
}
