using BadgeQuill.Domain.Common;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Rotating refresh token ledger supporting family-based reuse detection.
/// Only the SHA-256 hash is persisted; raw refresh tokens are never stored.
/// </summary>
public sealed class RefreshToken : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid TokenFamilyId { get; set; }

    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }
    public string? RevocationReason { get; set; }
    public string? ReplacedByTokenHash { get; set; }

    public string? CreatedByIpHmac { get; set; }
    public string? UserAgent { get; set; }

    public User User { get; set; } = null!;

    public bool IsRevoked => RevokedAtUtc.HasValue;
    public bool IsExpired(DateTime utcNow) => ExpiresAtUtc <= utcNow;
    public bool IsActive(DateTime utcNow) => !IsRevoked && !IsExpired(utcNow);
}
