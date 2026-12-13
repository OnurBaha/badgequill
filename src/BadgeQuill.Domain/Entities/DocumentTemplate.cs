using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

public sealed class DocumentTemplate : SoftDeletableEntity, ITenantEntity, IConcurrentEntity
{
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public DocumentCategory Category { get; set; } = DocumentCategory.Certificate;
    public TemplateOrientation Orientation { get; set; } = TemplateOrientation.Landscape;
    public TemplateBaseStyle BaseStyle { get; set; } = TemplateBaseStyle.ModernMinimal;

    public int CurrentVersion { get; set; } = 1;
    public int? DefaultValidityDays { get; set; }
    public bool IsActive { get; set; } = true;

    public uint RowVersion { get; set; }

    public Organization Organization { get; set; } = null!;
    public ICollection<DocumentTemplateVersion> Versions { get; set; } = new List<DocumentTemplateVersion>();
}
