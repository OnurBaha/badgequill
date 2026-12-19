using System.Text.Json;
using BadgeQuill.Application.Abstractions;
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

namespace BadgeQuill.Application.Features.ExternalApi;

public sealed record ExternalDocumentResponse(
    Guid Id,
    string DocumentCode,
    string Category,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    string Status,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    string? PayloadSha256,
    string VerifyUrl,
    string PdfUrl,
    string PngUrl,
    string ProofJsonUrl);

public sealed record ExternalIssueDocumentCommand(
    Guid TemplateId,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    DateTime? ExpiresAtUtc,
    string? MetadataJson,
    string BaseApiUrl,
    string? ClientIp = null) : IRequest<ExternalDocumentResponse>;

public sealed class ExternalIssueDocumentCommandValidator : AbstractValidator<ExternalIssueDocumentCommand>
{
    public ExternalIssueDocumentCommandValidator()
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

public sealed class ExternalIssueDocumentCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDocumentCodeGenerator codeGenerator,
    IDocumentCryptoService cryptoService,
    IWebhookEventEnqueuer webhookEnqueuer,
    IIpHashService ipHashService,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<ExternalIssueDocumentCommand, ExternalDocumentResponse>
{
    public async Task<ExternalDocumentResponse> Handle(
        ExternalIssueDocumentCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId
            ?? throw new UnauthorizedAppException("Valid API key organization context is required.");

        var org = await dbContext.Organizations
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        var template = await dbContext.DocumentTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId && t.IsActive, cancellationToken)
            ?? throw new NotFoundAppException("Active template not found in your organization.");

        var latestVersion = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == template.Id)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Template version not found.");

        // Associate automated external issuance with an active OrgAdmin user for FK provenance
        var actingUserId = tenantContext.UserId
            ?? await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Role == UserRole.OrgAdmin && u.IsActive)
                .OrderBy(u => u.CreatedAtUtc)
                .Select(u => (Guid?)u.Id)
                .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleAppException("No active organization administrator found for API issuance.", "missing_org_admin");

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

        var doc = new IssuedDocument
        {
            OrganizationId = orgId,
            TemplateVersionId = latestVersion.Id,
            CreatedByUserId = actingUserId,
            ApprovedByUserId = actingUserId,
            DocumentCode = codeGenerator.GenerateDocumentCode(now.Year),
            Category = template.Category,
            Title = TextNormalizer.NormalizeUnicode(request.Title),
            RecipientName = TextNormalizer.NormalizeUnicode(request.RecipientName),
            RecipientEmail = string.IsNullOrWhiteSpace(request.RecipientEmail) ? null : request.RecipientEmail.Trim(),
            IssuedAtUtc = now,
            ExpiresAtUtc = resolvedExpiry,
            Status = DocumentStatus.Issued,
            MetadataJson = CanonicalPayloadBuilder.NormalizeMetadataJson(request.MetadataJson)
        };

        cryptoService.SignIssuedDocument(doc, org);

        dbContext.IssuedDocuments.Add(doc);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = actingUserId,
            Action = "ExternalApiDocumentIssued",
            EntityType = nameof(IssuedDocument),
            EntityId = doc.Id.ToString(),
            DetailsJson = $$"""{"documentCode":"{{doc.DocumentCode}}"}""",
            IpHmac = ipHashService.HashIpAddress(request.ClientIp)
        });

        await webhookEnqueuer.EnqueueEventAsync(
            orgId,
            WebhookEventTypes.DocumentIssued,
            new
            {
                documentId = doc.Id,
                documentCode = doc.DocumentCode,
                title = doc.Title,
                recipientName = doc.RecipientName,
                category = doc.Category.ToString(),
                issuedAtUtc = doc.IssuedAtUtc,
                expiresAtUtc = doc.ExpiresAtUtc,
                source = "external_api"
            },
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        return MapResponse(doc, brandOptions.Value, request.BaseApiUrl);
    }

    internal static ExternalDocumentResponse MapResponse(
        IssuedDocument doc,
        BrandOptions brandOptions,
        string baseApiUrl)
    {
        var verifyUrl = $"{brandOptions.VerifyBaseUrl.TrimEnd('/')}/{doc.DocumentCode}";
        var apiBase = baseApiUrl.TrimEnd('/');

        return new ExternalDocumentResponse(
            doc.Id,
            doc.DocumentCode,
            doc.Category.ToString(),
            doc.Title,
            doc.RecipientName,
            doc.RecipientEmail,
            doc.Status.ToString(),
            doc.IssuedAtUtc,
            doc.ExpiresAtUtc,
            doc.PayloadSha256,
            verifyUrl,
            PdfUrl: $"{apiBase}/api/public/verify/{doc.DocumentCode}/pdf",
            PngUrl: $"{apiBase}/api/public/verify/{doc.DocumentCode}/png",
            ProofJsonUrl: $"{apiBase}/api/public/verify/{doc.DocumentCode}/proof.json");
    }
}

public sealed record ExternalGetDocumentByCodeQuery(string DocumentCode, string BaseApiUrl)
    : IRequest<ExternalDocumentResponse>;

public sealed class ExternalGetDocumentByCodeQueryHandler(
    IApplicationDbContext dbContext,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<ExternalGetDocumentByCodeQuery, ExternalDocumentResponse>
{
    public async Task<ExternalDocumentResponse> Handle(
        ExternalGetDocumentByCodeQuery request,
        CancellationToken cancellationToken)
    {
        var normalizedCode = request.DocumentCode.Trim().ToUpperInvariant();

        // Automatically scoped to the API key's OrganizationId via EF Core Named Global Query Filter
        var doc = await dbContext.IssuedDocuments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.DocumentCode == normalizedCode, cancellationToken)
            ?? throw new NotFoundAppException("Document not found in your organization.");

        return ExternalIssueDocumentCommandHandler.MapResponse(doc, brandOptions.Value, request.BaseApiUrl);
    }
}
