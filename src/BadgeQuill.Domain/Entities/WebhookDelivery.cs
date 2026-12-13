using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Domain.Entities;

/// <summary>
/// Outbox & retry delivery ledger for outbound organization webhooks.
/// </summary>
public sealed class WebhookDelivery : BaseEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public Guid WebhookEndpointId { get; set; }

    public string EventType { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";

    public int AttemptCount { get; set; }
    public WebhookDeliveryStatus Status { get; set; } = WebhookDeliveryStatus.Pending;
    public DateTime? NextRetryAtUtc { get; set; }
    public int? ResponseStatusCode { get; set; }
    public string? LastError { get; set; }
    public DateTime? AttemptedAtUtc { get; set; }

    public Organization Organization { get; set; } = null!;
    public WebhookEndpoint WebhookEndpoint { get; set; } = null!;
}
