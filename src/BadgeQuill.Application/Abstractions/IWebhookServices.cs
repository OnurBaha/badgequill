namespace BadgeQuill.Application.Abstractions;

public sealed record WebhookUrlCheckResult(bool IsAllowed, string? ErrorMessage);

public interface IWebhookUrlValidator
{
    Task<WebhookUrlCheckResult> ValidateAsync(string url, CancellationToken cancellationToken = default);
}

public interface IWebhookEventEnqueuer
{
    /// <summary>
    /// Enqueues outbox WebhookDelivery records for all active organization endpoints subscribed
    /// to <paramref name="eventType"/>. Does not call SaveChangesAsync so deliveries commit
    /// atomically alongside the originating business transaction.
    /// </summary>
    Task EnqueueEventAsync(
        Guid organizationId,
        string eventType,
        object payload,
        CancellationToken cancellationToken = default);
}

public interface IWebhookDispatcherProcessor
{
    Task<int> DispatchPendingDeliveriesAsync(CancellationToken cancellationToken = default);
    Task<bool> DispatchSingleDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken = default);
}
