using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Core issued credential / verifiable document record.
/// Lifecycle-governed (never soft-deleted; invalidated exclusively via Revoked status).
/// Does NOT store a mutable VerificationCount column to avoid PostgreSQL MVCC hot-row bloat.
/// </summary>
public sealed class IssuedDocument : AuditableEntity, ITenantEntity, IConcurrentEntity
{
    public Guid OrganizationId { get; set; }
    public Guid TemplateVersionId { get; set; }
    public Guid? BatchId { get; set; }
    public Guid? RenewedFromDocumentId { get; set; }

    public Guid CreatedByUserId { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public Guid? RevokedByUserId { get; set; }

    public string DocumentCode { get; set; } = string.Empty;
    public DocumentCategory Category { get; set; } = DocumentCategory.Certificate;
    public string Title { get; set; } = string.Empty;
    public string RecipientName { get; set; } = string.Empty;
    public string? RecipientEmail { get; set; }
    public string? NormalizedRecipientEmail { get; set; }

    public DateTime? IssuedAtUtc { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }

    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;
    public string? RejectionReason { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public string? RevocationReason { get; set; }

    public DateTime? LastRenewalReminderSentAtUtc { get; set; }
    public int RenewalReminderStage { get; set; }
    public bool IsPublicInWallet { get; set; } = true;

    public string MetadataJson { get; set; } = "{}";

    public string? SigningKeyId { get; set; }
    public string? PayloadSha256 { get; set; }
    public string? HmacSignature { get; set; }
    public string? Ed25519Signature { get; set; }
    public string? StatusSignature { get; set; }

    public uint RowVersion { get; set; }

    public Organization Organization { get; set; } = null!;
    public DocumentTemplateVersion TemplateVersion { get; set; } = null!;
    public IssuanceBatch? Batch { get; set; }
    public IssuedDocument? RenewedFromDocument { get; set; }
    public ICollection<IssuedDocument> RenewedDocuments { get; set; } = new List<IssuedDocument>();

    public User CreatedByUser { get; set; } = null!;
    public User? ApprovedByUser { get; set; }
    public User? RevokedByUser { get; set; }
    public ICollection<VerificationLog> VerificationLogs { get; set; } = new List<VerificationLog>();
}
