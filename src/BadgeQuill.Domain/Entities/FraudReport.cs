using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Verifier-submitted suspicious document or suspected forgery report.
/// Links optionally to an IssuedDocument/Organization when the attempted code matches a known record.
/// </summary>
public sealed class FraudReport : BaseEntity
{
    public Guid? IssuedDocumentId { get; set; }
    public Guid? OrganizationId { get; set; }

    public string AttemptedCode { get; set; } = string.Empty;
    public string ReasonCategory { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string? ReporterEmail { get; set; }
    public string? ReporterIpHmac { get; set; }

    public FraudReportStatus Status { get; set; } = FraudReportStatus.Open;
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ResolutionNote { get; set; }
}
