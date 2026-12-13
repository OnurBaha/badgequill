namespace BadgeQuill.Domain.Common;

/// <summary>
/// Marks strictly tenant-owned entities enforced by EF Core 10 Named Global Query Filters
/// and PostgreSQL composite foreign keys.
/// </summary>
public interface ITenantEntity
{
    Guid OrganizationId { get; set; }
}
