namespace BadgeQuill.Domain.Common;

/// <summary>
/// Base class for catalog/configuration entities that support logical deletion
/// with EF Core 10 Named Global Query Filters and partial unique indexes.
/// </summary>
public abstract class SoftDeletableEntity : AuditableEntity
{
    public DateTime? DeletedAtUtc { get; set; }
}
