using BadgeQuill.Domain.Common;

namespace BadgeQuill.Domain.Entities;

public sealed class WebhookEndpoint : SoftDeletableEntity, ITenantEntity
{
    public Guid OrganizationId { get; set; }
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Encrypted at rest (Data Protection / AES-GCM) so outbound workers can sign
    /// webhook payloads with HMAC-SHA256. Never stored in plaintext or one-way hashed.
    /// </summary>
    public string SigningSecretEncrypted { get; set; } = string.Empty;
    public string SubscribedEventsJson { get; set; } = "[]";
    public bool IsActive { get; set; } = true;

    public Organization Organization { get; set; } = null!;
    public ICollection<WebhookDelivery> Deliveries { get; set; } = new List<WebhookDelivery>();
}
