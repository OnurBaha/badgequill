using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Application.Features.Templates.Dtos;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Text;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Application.Features.Templates;

public sealed record GetTemplatesQuery(DocumentCategory? Category = null, bool? IsActive = null)
    : IRequest<IReadOnlyList<TemplateSummaryDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class GetTemplatesQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetTemplatesQuery, IReadOnlyList<TemplateSummaryDto>>
{
    public async Task<IReadOnlyList<TemplateSummaryDto>> Handle(
        GetTemplatesQuery request,
        CancellationToken cancellationToken)
    {
        var query = dbContext.DocumentTemplates.AsNoTracking();

        if (request.Category.HasValue)
        {
            query = query.Where(t => t.Category == request.Category.Value);
        }

        if (request.IsActive.HasValue)
        {
            query = query.Where(t => t.IsActive == request.IsActive.Value);
        }

        return await query
            .OrderByDescending(t => t.CreatedAtUtc)
            .Select(t => new TemplateSummaryDto(
                t.Id,
                t.Name,
                t.Category.ToString(),
                t.Orientation.ToString(),
                t.BaseStyle.ToString(),
                t.CurrentVersion,
                t.DefaultValidityDays,
                t.IsActive,
                t.Versions
                    .OrderByDescending(v => v.VersionNumber)
                    .Select(v => (Guid?)v.Id)
                    .FirstOrDefault(),
                t.Versions
                    .OrderByDescending(v => v.VersionNumber)
                    .Select(v => v.BackgroundImagePath)
                    .FirstOrDefault(),
                t.CreatedAtUtc,
                t.UpdatedAtUtc,
                t.Versions
                    .OrderByDescending(v => v.VersionNumber)
                    .Select(v => v.LayoutConfigJson)
                    .FirstOrDefault(),
                t.Versions
                    .OrderByDescending(v => v.VersionNumber)
                    .Select(v => v.SchemaFieldsJson)
                    .FirstOrDefault(),
                t.Versions
                    .OrderByDescending(v => v.VersionNumber)
                    .Select(v => v.PrimarySignerSnapshotJson)
                    .FirstOrDefault()))
            .ToListAsync(cancellationToken);
    }
}

public sealed record GetTemplateByIdQuery(Guid TemplateId)
    : IRequest<TemplateDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class GetTemplateByIdQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetTemplateByIdQuery, TemplateDetailDto>
{
    public async Task<TemplateDetailDto> Handle(GetTemplateByIdQuery request, CancellationToken cancellationToken)
    {
        var template = await dbContext.DocumentTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken)
            ?? throw new NotFoundAppException("Template not found.");

        var latest = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == template.Id)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Template version not found.");

        return new TemplateDetailDto(
            template.Id,
            template.Name,
            template.Category.ToString(),
            template.Orientation.ToString(),
            template.BaseStyle.ToString(),
            template.CurrentVersion,
            template.DefaultValidityDays,
            template.IsActive,
            MapVersion(latest),
            template.CreatedAtUtc,
            template.UpdatedAtUtc);
    }

    internal static TemplateVersionDto MapVersion(DocumentTemplateVersion v) => new(
        v.Id,
        v.TemplateId,
        v.VersionNumber,
        v.Orientation.ToString(),
        v.BaseStyle.ToString(),
        v.BackgroundImagePath,
        v.PrimarySignerId,
        v.PrimarySignerSnapshotJson,
        v.SecondarySignerId,
        v.SecondarySignerSnapshotJson,
        v.LayoutConfigJson,
        v.SchemaFieldsJson,
        v.CreatedAtUtc);
}

public sealed record GetTemplateVersionsQuery(Guid TemplateId)
    : IRequest<IReadOnlyList<TemplateVersionDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class GetTemplateVersionsQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetTemplateVersionsQuery, IReadOnlyList<TemplateVersionDto>>
{
    public async Task<IReadOnlyList<TemplateVersionDto>> Handle(
        GetTemplateVersionsQuery request,
        CancellationToken cancellationToken)
    {
        return await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == request.TemplateId)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new TemplateVersionDto(
                v.Id,
                v.TemplateId,
                v.VersionNumber,
                v.Orientation.ToString(),
                v.BaseStyle.ToString(),
                v.BackgroundImagePath,
                v.PrimarySignerId,
                v.PrimarySignerSnapshotJson,
                v.SecondarySignerId,
                v.SecondarySignerSnapshotJson,
                v.LayoutConfigJson,
                v.SchemaFieldsJson,
                v.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }
}

public sealed record CreateTemplateCommand(
    string Name,
    DocumentCategory Category,
    TemplateOrientation Orientation,
    TemplateBaseStyle BaseStyle,
    int? DefaultValidityDays,
    Guid? PrimarySignerId,
    Guid? SecondarySignerId,
    string? LayoutConfigJson,
    string? SchemaFieldsJson) : IRequest<TemplateDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class CreateTemplateCommandValidator : AbstractValidator<CreateTemplateCommand>
{
    public CreateTemplateCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.DefaultValidityDays)
            .InclusiveBetween(1, 3650)
            .When(x => x.DefaultValidityDays.HasValue);
        RuleFor(x => x.LayoutConfigJson)
            .Must(TemplateJsonHelper.IsValidJsonObject)
            .When(x => !string.IsNullOrWhiteSpace(x.LayoutConfigJson))
            .WithMessage("LayoutConfigJson must be a valid JSON object.");
        RuleFor(x => x.SchemaFieldsJson)
            .Must(TemplateJsonHelper.IsValidJsonArray)
            .When(x => !string.IsNullOrWhiteSpace(x.SchemaFieldsJson))
            .WithMessage("SchemaFieldsJson must be a valid JSON array.");
    }
}

public sealed class CreateTemplateCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext)
    : IRequestHandler<CreateTemplateCommand, TemplateDetailDto>
{
    public async Task<TemplateDetailDto> Handle(CreateTemplateCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;

        var primarySigner = await ResolveTenantSignerAsync(dbContext, request.PrimarySignerId, cancellationToken);
        var secondarySigner = await ResolveTenantSignerAsync(dbContext, request.SecondarySignerId, cancellationToken);

        var template = new DocumentTemplate
        {
            OrganizationId = orgId,
            Name = TextNormalizer.NormalizeUnicode(request.Name),
            Category = request.Category,
            Orientation = request.Orientation,
            BaseStyle = request.BaseStyle,
            CurrentVersion = 1,
            DefaultValidityDays = request.DefaultValidityDays,
            IsActive = true
        };

        var version = new DocumentTemplateVersion
        {
            OrganizationId = orgId,
            TemplateId = template.Id,
            VersionNumber = 1,
            Orientation = request.Orientation,
            BaseStyle = request.BaseStyle,
            PrimarySignerId = primarySigner?.Id,
            PrimarySignerSnapshotJson = DocumentRenderModelAssembler.SerializeSignerSnapshot(primarySigner),
            SecondarySignerId = secondarySigner?.Id,
            SecondarySignerSnapshotJson = DocumentRenderModelAssembler.SerializeSignerSnapshot(secondarySigner),
            LayoutConfigJson = string.IsNullOrWhiteSpace(request.LayoutConfigJson) ? "{}" : request.LayoutConfigJson.Trim(),
            SchemaFieldsJson = string.IsNullOrWhiteSpace(request.SchemaFieldsJson) ? "[]" : request.SchemaFieldsJson.Trim()
        };

        dbContext.DocumentTemplates.Add(template);
        dbContext.DocumentTemplateVersions.Add(version);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new TemplateDetailDto(
            template.Id,
            template.Name,
            template.Category.ToString(),
            template.Orientation.ToString(),
            template.BaseStyle.ToString(),
            template.CurrentVersion,
            template.DefaultValidityDays,
            template.IsActive,
            GetTemplateByIdQueryHandler.MapVersion(version),
            template.CreatedAtUtc,
            template.UpdatedAtUtc);
    }

    internal static async Task<OrganizationSigner?> ResolveTenantSignerAsync(
        IApplicationDbContext dbContext,
        Guid? signerId,
        CancellationToken cancellationToken)
    {
        if (!signerId.HasValue)
        {
            return null;
        }

        return await dbContext.OrganizationSigners
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == signerId.Value, cancellationToken)
            ?? throw new NotFoundAppException($"Signer '{signerId.Value}' was not found in your organization.");
    }
}

public sealed record UpdateTemplateCommand(
    Guid TemplateId,
    string Name,
    DocumentCategory Category,
    TemplateOrientation Orientation,
    TemplateBaseStyle BaseStyle,
    int? DefaultValidityDays,
    bool IsActive,
    Guid? PrimarySignerId,
    Guid? SecondarySignerId,
    string? LayoutConfigJson,
    string? SchemaFieldsJson) : IRequest<TemplateDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class UpdateTemplateCommandValidator : AbstractValidator<UpdateTemplateCommand>
{
    public UpdateTemplateCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.DefaultValidityDays)
            .InclusiveBetween(1, 3650)
            .When(x => x.DefaultValidityDays.HasValue);
        RuleFor(x => x.LayoutConfigJson)
            .Must(TemplateJsonHelper.IsValidJsonObject)
            .When(x => !string.IsNullOrWhiteSpace(x.LayoutConfigJson))
            .WithMessage("LayoutConfigJson must be a valid JSON object.");
        RuleFor(x => x.SchemaFieldsJson)
            .Must(TemplateJsonHelper.IsValidJsonArray)
            .When(x => !string.IsNullOrWhiteSpace(x.SchemaFieldsJson))
            .WithMessage("SchemaFieldsJson must be a valid JSON array.");
    }
}

public sealed class UpdateTemplateCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext)
    : IRequestHandler<UpdateTemplateCommand, TemplateDetailDto>
{
    public async Task<TemplateDetailDto> Handle(UpdateTemplateCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;

        var template = await dbContext.DocumentTemplates
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken)
            ?? throw new NotFoundAppException("Template not found.");

        var previousVersion = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == template.Id)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken);

        var primarySigner = await CreateTemplateCommandHandler.ResolveTenantSignerAsync(dbContext, request.PrimarySignerId, cancellationToken);
        var secondarySigner = await CreateTemplateCommandHandler.ResolveTenantSignerAsync(dbContext, request.SecondarySignerId, cancellationToken);

        // Bump version and insert an immutable snapshot row so previously issued PDFs remain unchanged forever
        var nextVersionNumber = template.CurrentVersion + 1;

        template.Name = TextNormalizer.NormalizeUnicode(request.Name);
        template.Category = request.Category;
        template.Orientation = request.Orientation;
        template.BaseStyle = request.BaseStyle;
        template.DefaultValidityDays = request.DefaultValidityDays;
        template.IsActive = request.IsActive;
        template.CurrentVersion = nextVersionNumber;

        var newVersion = new DocumentTemplateVersion
        {
            OrganizationId = orgId,
            TemplateId = template.Id,
            VersionNumber = nextVersionNumber,
            Orientation = request.Orientation,
            BaseStyle = request.BaseStyle,
            BackgroundImagePath = previousVersion?.BackgroundImagePath,
            PrimarySignerId = primarySigner?.Id,
            PrimarySignerSnapshotJson = DocumentRenderModelAssembler.SerializeSignerSnapshot(primarySigner),
            SecondarySignerId = secondarySigner?.Id,
            SecondarySignerSnapshotJson = DocumentRenderModelAssembler.SerializeSignerSnapshot(secondarySigner),
            LayoutConfigJson = string.IsNullOrWhiteSpace(request.LayoutConfigJson)
                ? previousVersion?.LayoutConfigJson ?? "{}"
                : request.LayoutConfigJson.Trim(),
            SchemaFieldsJson = string.IsNullOrWhiteSpace(request.SchemaFieldsJson)
                ? previousVersion?.SchemaFieldsJson ?? "[]"
                : request.SchemaFieldsJson.Trim()
        };

        dbContext.DocumentTemplateVersions.Add(newVersion);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new TemplateDetailDto(
            template.Id,
            template.Name,
            template.Category.ToString(),
            template.Orientation.ToString(),
            template.BaseStyle.ToString(),
            template.CurrentVersion,
            template.DefaultValidityDays,
            template.IsActive,
            GetTemplateByIdQueryHandler.MapVersion(newVersion),
            template.CreatedAtUtc,
            template.UpdatedAtUtc);
    }
}

public sealed record UploadTemplateBackgroundCommand(Guid TemplateId, Stream FileStream, string FileName)
    : IRequest<TemplateDetailDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class UploadTemplateBackgroundCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IBrandAssetStorageService assetStorage)
    : IRequestHandler<UploadTemplateBackgroundCommand, TemplateDetailDto>
{
    public async Task<TemplateDetailDto> Handle(
        UploadTemplateBackgroundCommand request,
        CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;

        var template = await dbContext.DocumentTemplates
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken)
            ?? throw new NotFoundAppException("Template not found.");

        var previousVersion = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == template.Id)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Template version not found.");

        var stored = await assetStorage.SaveImageAssetAsync(
            orgId,
            "backgrounds",
            request.FileName,
            request.FileStream,
            cancellationToken);

        var nextVersionNumber = template.CurrentVersion + 1;
        template.CurrentVersion = nextVersionNumber;
        template.BaseStyle = TemplateBaseStyle.CustomUpload;

        var newVersion = new DocumentTemplateVersion
        {
            OrganizationId = orgId,
            TemplateId = template.Id,
            VersionNumber = nextVersionNumber,
            Orientation = previousVersion.Orientation,
            BaseStyle = TemplateBaseStyle.CustomUpload,
            BackgroundImagePath = stored.StorageKey,
            PrimarySignerId = previousVersion.PrimarySignerId,
            PrimarySignerSnapshotJson = previousVersion.PrimarySignerSnapshotJson,
            SecondarySignerId = previousVersion.SecondarySignerId,
            SecondarySignerSnapshotJson = previousVersion.SecondarySignerSnapshotJson,
            LayoutConfigJson = previousVersion.LayoutConfigJson,
            SchemaFieldsJson = previousVersion.SchemaFieldsJson
        };

        dbContext.DocumentTemplateVersions.Add(newVersion);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new TemplateDetailDto(
            template.Id,
            template.Name,
            template.Category.ToString(),
            template.Orientation.ToString(),
            template.BaseStyle.ToString(),
            template.CurrentVersion,
            template.DefaultValidityDays,
            template.IsActive,
            GetTemplateByIdQueryHandler.MapVersion(newVersion),
            template.CreatedAtUtc,
            template.UpdatedAtUtc);
    }
}

public sealed record DeleteTemplateCommand(Guid TemplateId) : IRequest<Unit>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class DeleteTemplateCommandHandler(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<DeleteTemplateCommand, Unit>
{
    public async Task<Unit> Handle(DeleteTemplateCommand request, CancellationToken cancellationToken)
    {
        var template = await dbContext.DocumentTemplates
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken)
            ?? throw new NotFoundAppException("Template not found.");

        // Soft delete keeps immutable DocumentTemplateVersions intact for all previously issued documents
        template.IsActive = false;
        template.DeletedAtUtc = dateTimeProvider.UtcNowMicrosecondPrecision;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Unit.Value;
    }
}

public sealed record PreviewTemplatePdfCommand(
    Guid TemplateId,
    string? SampleRecipientName = null,
    string? SampleTitle = null,
    string? SampleMetadataJson = null) : IRequest<byte[]>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin, UserRole.Approver, UserRole.Issuer];
    public bool RequireOrganizationContext => true;
}

public sealed class PreviewTemplatePdfCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IBrandAssetStorageService assetStorage,
    IDocumentRenderer documentRenderer,
    IDateTimeProvider dateTimeProvider,
    IOptions<BrandOptions> brandOptions)
    : IRequestHandler<PreviewTemplatePdfCommand, byte[]>
{
    public async Task<byte[]> Handle(PreviewTemplatePdfCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;

        var org = await dbContext.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orgId, cancellationToken)
            ?? throw new NotFoundAppException("Organization not found.");

        var template = await dbContext.DocumentTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TemplateId, cancellationToken)
            ?? throw new NotFoundAppException("Template not found.");

        var version = await dbContext.DocumentTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == template.Id)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundAppException("Template version not found.");

        var renderModel = await DocumentRenderModelAssembler.AssemblePreviewAsync(
            org,
            template,
            version,
            brandOptions.Value,
            assetStorage,
            dateTimeProvider.UtcNowMicrosecondPrecision,
            request.SampleRecipientName,
            request.SampleTitle,
            request.SampleMetadataJson,
            cancellationToken);

        return documentRenderer.RenderPdf(renderModel);
    }
}

internal static class TemplateJsonHelper
{
    public static bool IsValidJsonObject(string? json)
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

    public static bool IsValidJsonArray(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return true;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Array;
        }
        catch
        {
            return false;
        }
    }
}
