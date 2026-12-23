namespace BadgeQuill.Application.Features.Templates.Dtos;

public sealed record SignerSnapshotDto(
    string FullName,
    string Title,
    string? SignatureImagePath);

public sealed record TemplateVersionDto(
    Guid Id,
    Guid TemplateId,
    int VersionNumber,
    string Orientation,
    string BaseStyle,
    string? BackgroundImagePath,
    Guid? PrimarySignerId,
    string? PrimarySignerSnapshotJson,
    Guid? SecondarySignerId,
    string? SecondarySignerSnapshotJson,
    string LayoutConfigJson,
    string SchemaFieldsJson,
    DateTime CreatedAtUtc);

public sealed record TemplateSummaryDto(
    Guid Id,
    string Name,
    string Category,
    string Orientation,
    string BaseStyle,
    int CurrentVersion,
    int? DefaultValidityDays,
    bool IsActive,
    Guid? LatestVersionId,
    string? BackgroundImagePath,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string? LatestLayoutConfigJson = null,
    string? LatestSchemaFieldsJson = null,
    string? LatestPrimarySignerSnapshotJson = null);

public sealed record TemplateDetailDto(
    Guid Id,
    string Name,
    string Category,
    string Orientation,
    string BaseStyle,
    int CurrentVersion,
    int? DefaultValidityDays,
    bool IsActive,
    TemplateVersionDto LatestVersion,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);
