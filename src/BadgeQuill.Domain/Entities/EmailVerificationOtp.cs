using BadgeQuill.Domain.Common;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Brute-force protected 6-digit OTP record for Tier 1 corporate domain email verification.
/// </summary>
public sealed class EmailVerificationOtp : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }

    public string TargetEmail { get; set; } = string.Empty;
    public string NormalizedTargetEmail { get; set; } = string.Empty;
    public string OtpHash { get; set; } = string.Empty;

    public DateTime ExpiresAtUtc { get; set; }
    public int AttemptCount { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
    public DateTime? InvalidatedAtUtc { get; set; }

    public Organization Organization { get; set; } = null!;
    public User User { get; set; } = null!;
}
