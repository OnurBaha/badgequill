using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

public sealed class KybVerificationRequest : AuditableEntity, ITenantEntity, IConcurrentEntity
{
    public Guid OrganizationId { get; set; }
    public Guid SubmittedByUserId { get; set; }

    public string LegalEntityName { get; set; } = string.Empty;
    public string TaxNumber { get; set; } = string.Empty;
    public string TaxOffice { get; set; } = string.Empty;
    public string? MersisNumber { get; set; }

    public string TaxCertificateFilePath { get; set; } = string.Empty;
    public string? AuthorizationLetterFilePath { get; set; }

    public KybStatus Status { get; set; } = KybStatus.PendingReview;
    public Guid? ReviewedByAdminId { get; set; }
    public string? ReviewNote { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }

    public uint RowVersion { get; set; }

    public Organization Organization { get; set; } = null!;
    public User SubmittedByUser { get; set; } = null!;
    public User? ReviewedByAdmin { get; set; }
}
