namespace BadgeQuill.Domain.Common;

/// <summary>
/// Base class for lifecycle-governed entities (such as IssuedDocuments) that are updated
/// over time but must NEVER be soft-deleted.
/// </summary>
public abstract class AuditableEntity : BaseEntity
{
    public DateTime? UpdatedAtUtc { get; set; }
}
