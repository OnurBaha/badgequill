using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Append-only verification telemetry & fraud signal log.
/// IssuedDocumentId and OrganizationId are nullable so NotFound scans can be recorded cleanly.
/// </summary>
public sealed class VerificationLog : BaseEntity
{
    public Guid? IssuedDocumentId { get; set; }
    public Guid? OrganizationId { get; set; }

    public string AttemptedCode { get; set; } = string.Empty;
    public DateTime VerifiedAtUtc { get; set; }
    public VerificationResultStatus ResultStatus { get; set; }

    /// <summary>
    /// Keyed HMAC-SHA256 of the verifier IP using a server-side secret pepper (KVKK-safe).
    /// </summary>
    public string? VerifierIpHmac { get; set; }
    public string? UserAgent { get; set; }
    public VerificationSource Source { get; set; } = VerificationSource.DirectLink;
    public bool IsBotSuspected { get; set; }

    public IssuedDocument? IssuedDocument { get; set; }
    public Organization? Organization { get; set; }
}
