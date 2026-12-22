using BadgeQuill.Domain.Common;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Recipient credential wallet profile keyed by normalized email.
/// Enables passwordless email-OTP credential access across all issuing organizations
/// and an opt-in public portfolio URL (/u/{PublicSlug}).
/// </summary>
public sealed class RecipientWalletProfile : AuditableEntity
{
    public string Email { get; set; } = string.Empty;
    public string NormalizedEmail { get; set; } = string.Empty;

    public string PublicSlug { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Headline { get; set; }
    public bool IsPublicProfileEnabled { get; set; }

    public uint RowVersion { get; set; }
}
