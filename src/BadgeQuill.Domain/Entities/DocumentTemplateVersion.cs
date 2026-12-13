using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Immutable snapshot of a template version including frozen signer metadata and layout JSON.
/// Issued documents reference this row so historical PDFs remain 100% consistent forever.
/// </summary>
public sealed class DocumentTemplateVersion : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid TemplateId { get; set; }
    public int VersionNumber { get; set; }

    public TemplateOrientation Orientation { get; set; } = TemplateOrientation.Landscape;
    public TemplateBaseStyle BaseStyle { get; set; } = TemplateBaseStyle.ModernMinimal;
    public string? BackgroundImagePath { get; set; }

    public Guid? PrimarySignerId { get; set; }
    public string? PrimarySignerSnapshotJson { get; set; }
    public Guid? SecondarySignerId { get; set; }
    public string? SecondarySignerSnapshotJson { get; set; }

    public string LayoutConfigJson { get; set; } = "{}";
    public string SchemaFieldsJson { get; set; } = "[]";

    public Organization Organization { get; set; } = null!;
    public DocumentTemplate Template { get; set; } = null!;
    public OrganizationSigner? PrimarySigner { get; set; }
    public OrganizationSigner? SecondarySigner { get; set; }
}
