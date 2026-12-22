using BadgeQuill.Domain.Common;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Single-use 6-digit passwordless login OTP for Recipient Credential Wallet access.
/// Stores only a keyed HMAC-SHA256 hash and enforces attempt lockout.
/// </summary>
public sealed class RecipientWalletOtp : BaseEntity
{
    public string Email { get; set; } = string.Empty;
    public string NormalizedEmail { get; set; } = string.Empty;

    public string OtpHash { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public int AttemptCount { get; set; }

    public DateTime? ConsumedAtUtc { get; set; }
    public DateTime? InvalidatedAtUtc { get; set; }
    public string? RequestedByIpHmac { get; set; }

    public bool IsUsable(DateTime utcNow, int maxAttempts) =>
        !ConsumedAtUtc.HasValue
        && !InvalidatedAtUtc.HasValue
        && AttemptCount < maxAttempts
        && ExpiresAtUtc > utcNow;
}
