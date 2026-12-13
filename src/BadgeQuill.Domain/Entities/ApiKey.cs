using BadgeQuill.Domain.Common;

namespace BadgeQuill.Domain.Entities;

public sealed class ApiKey : SoftDeletableEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string KeyPrefix { get; set; } = string.Empty;

    /// <summary>
    /// SHA-256 hash of the API key. Raw API keys are NEVER stored in the database.
    /// </summary>
    public string KeyHash { get; set; } = string.Empty;
    public string Scopes { get; set; } = "documents:read documents:write";

    public DateTime? LastUsedAtUtc { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public bool IsRevoked { get; set; }

    public Organization Organization { get; set; } = null!;
}
