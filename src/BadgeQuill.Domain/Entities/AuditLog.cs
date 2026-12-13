using BadgeQuill.Domain.Common;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Append-only administrative and security audit trail.
/// </summary>
public sealed class AuditLog : BaseEntity
{
    public Guid? OrganizationId { get; set; }
    public Guid? UserId { get; set; }

    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string DetailsJson { get; set; } = "{}";
    public string? IpHmac { get; set; }

    public Organization? Organization { get; set; }
    public User? User { get; set; }
}
