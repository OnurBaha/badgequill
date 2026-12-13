using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

public sealed class IssuanceBatch : AuditableEntity, ITenantEntity, IConcurrentEntity
{
    public Guid OrganizationId { get; set; }
    public Guid TemplateVersionId { get; set; }
    public Guid CreatedByUserId { get; set; }

    public string BatchName { get; set; } = string.Empty;
    public int TotalCount { get; set; }
    public int ProcessedCount { get; set; }
    public int SuccessCount { get; set; }
    public int FailedCount { get; set; }

    public BatchStatus Status { get; set; } = BatchStatus.Queued;
    public string? ErrorSummaryJson { get; set; }

    public uint RowVersion { get; set; }

    public Organization Organization { get; set; } = null!;
    public DocumentTemplateVersion TemplateVersion { get; set; } = null!;
    public User CreatedByUser { get; set; } = null!;
    public ICollection<IssuedDocument> Documents { get; set; } = new List<IssuedDocument>();
}
