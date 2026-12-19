using System.Text.Encodings.Web;
using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Infrastructure.Webhooks;

/// <summary>
/// Transactional outbox enqueuer that writes WebhookDelivery rows in the same DbContext
/// unit of work as the originating business action.
/// </summary>
public sealed class WebhookEventEnqueuer(
    IApplicationDbContext dbContext,
    IDateTimeProvider dateTimeProvider) : IWebhookEventEnqueuer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public async Task EnqueueEventAsync(
        Guid organizationId,
        string eventType,
        object payload,
        CancellationToken cancellationToken = default)
    {
        var activeEndpoints = await dbContext.WebhookEndpoints
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .Where(w => w.OrganizationId == organizationId && w.IsActive)
            .ToListAsync(cancellationToken);

        if (activeEndpoints.Count == 0)
        {
            return;
        }

        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var envelope = new
        {
            id = Guid.CreateVersion7(),
            @event = eventType,
            organizationId,
            occurredAtUtc = now,
            data = payload
        };

        var payloadJson = JsonSerializer.Serialize(envelope, JsonOptions);

        foreach (var endpoint in activeEndpoints)
        {
            if (!IsSubscribed(endpoint.SubscribedEventsJson, eventType))
            {
                continue;
            }

            dbContext.WebhookDeliveries.Add(new WebhookDelivery
            {
                OrganizationId = organizationId,
                WebhookEndpointId = endpoint.Id,
                EventType = eventType,
                PayloadJson = payloadJson,
                AttemptCount = 0,
                Status = WebhookDeliveryStatus.Pending,
                NextRetryAtUtc = now
            });
        }
    }

    private static bool IsSubscribed(string? subscribedEventsJson, string eventType)
    {
        if (string.Equals(eventType, WebhookEventTypes.WebhookTest, StringComparison.Ordinal))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(subscribedEventsJson))
        {
            return false;
        }

        try
        {
            var events = JsonSerializer.Deserialize<string[]>(subscribedEventsJson);
            return events is not null &&
                (events.Contains("*", StringComparer.Ordinal) ||
                 events.Contains(eventType, StringComparer.Ordinal));
        }
        catch
        {
            return false;
        }
    }
}
