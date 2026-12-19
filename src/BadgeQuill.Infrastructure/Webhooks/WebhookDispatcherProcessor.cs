using System.Text;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Webhooks;

/// <summary>
/// Outbox webhook delivery processor featuring:
/// - Live SSRF re-validation right before dispatch (defends against DNS rebinding)
/// - AES-256-GCM secret decryption + timestamped HMAC-SHA256 signing (`X-Signature-256`)
/// - Disabled HTTP redirects (`AllowAutoRedirect = false`)
/// - Exponential retry backoff and DeadLetter promotion
/// </summary>
public sealed class WebhookDispatcherProcessor(
    IApplicationDbContext dbContext,
    IHttpClientFactory httpClientFactory,
    IWebhookUrlValidator urlValidator,
    ISecretProtector secretProtector,
    IDateTimeProvider dateTimeProvider,
    IOptions<WebhookOptions> webhookOptions,
    ILogger<WebhookDispatcherProcessor> logger) : IWebhookDispatcherProcessor
{
    public const string HttpClientName = "BadgeQuillWebhookClient";

    private static readonly TimeSpan[] BackoffSchedule =
    [
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(30)
    ];

    public async Task<int> DispatchPendingDeliveriesAsync(CancellationToken cancellationToken = default)
    {
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var batchSize = webhookOptions.Value.BatchSize > 0 ? webhookOptions.Value.BatchSize : 25;

        var pending = await dbContext.WebhookDeliveries
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .Include(d => d.WebhookEndpoint)
            .Where(d =>
                (d.Status == WebhookDeliveryStatus.Pending || d.Status == WebhookDeliveryStatus.Retrying) &&
                (d.NextRetryAtUtc == null || d.NextRetryAtUtc <= now))
            .OrderBy(d => d.NextRetryAtUtc ?? d.CreatedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        foreach (var delivery in pending)
        {
            await DeliverInternalAsync(delivery, cancellationToken);
        }

        if (pending.Count > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return pending.Count;
    }

    public async Task<bool> DispatchSingleDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken = default)
    {
        var delivery = await dbContext.WebhookDeliveries
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .Include(d => d.WebhookEndpoint)
            .FirstOrDefaultAsync(d => d.Id == deliveryId, cancellationToken);

        if (delivery is null)
        {
            return false;
        }

        await DeliverInternalAsync(delivery, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return delivery.Status == WebhookDeliveryStatus.Delivered;
    }

    public static string BuildWebhookPurpose(Guid endpointId) => $"webhook-secret:{endpointId:N}";

    public static string ComputeWebhookSignature(long unixTimestamp, string payloadJson, string signingSecret)
    {
        var signedPayload = $"{unixTimestamp}.{payloadJson}";
        return "sha256=" + CryptoTokenHelper.ComputeHmacSha256Hex(signedPayload, signingSecret);
    }

    private async Task DeliverInternalAsync(WebhookDelivery delivery, CancellationToken cancellationToken)
    {
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var maxAttempts = webhookOptions.Value.MaxDeliveryAttempts > 0 ? webhookOptions.Value.MaxDeliveryAttempts : 5;
        delivery.AttemptCount++;
        delivery.AttemptedAtUtc = now;

        var endpoint = delivery.WebhookEndpoint;
        if (endpoint is null || !endpoint.IsActive || endpoint.DeletedAtUtc.HasValue)
        {
            delivery.Status = WebhookDeliveryStatus.DeadLetter;
            delivery.NextRetryAtUtc = null;
            delivery.LastError = "Webhook endpoint is inactive or deleted.";
            return;
        }

        // Re-validate against SSRF right before sending to defend against DNS rebinding
        var urlCheck = await urlValidator.ValidateAsync(endpoint.Url, cancellationToken);
        if (!urlCheck.IsAllowed)
        {
            delivery.Status = WebhookDeliveryStatus.DeadLetter;
            delivery.NextRetryAtUtc = null;
            delivery.LastError = $"Blocked by SSRF policy: {urlCheck.ErrorMessage}";
            logger.LogWarning("Blocked webhook delivery {DeliveryId} to {Url}: {Reason}", delivery.Id, endpoint.Url, urlCheck.ErrorMessage);
            return;
        }

        try
        {
            var signingSecret = secretProtector.Unprotect(
                endpoint.SigningSecretEncrypted,
                BuildWebhookPurpose(endpoint.Id));

            var unixTimestamp = new DateTimeOffset(now).ToUnixTimeSeconds();
            var signatureHeader = ComputeWebhookSignature(unixTimestamp, delivery.PayloadJson, signingSecret);

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.Url)
            {
                Content = new StringContent(delivery.PayloadJson, Encoding.UTF8, "application/json")
            };

            request.Headers.Add("X-BadgeQuill-Event", delivery.EventType);
            request.Headers.Add("X-BadgeQuill-Delivery", delivery.Id.ToString("D"));
            request.Headers.Add("X-BadgeQuill-Timestamp", unixTimestamp.ToString());
            request.Headers.Add("X-Signature-256", signatureHeader);

            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, cancellationToken);

            delivery.ResponseStatusCode = (int)response.StatusCode;

            if (response.IsSuccessStatusCode)
            {
                delivery.Status = WebhookDeliveryStatus.Delivered;
                delivery.NextRetryAtUtc = null;
                delivery.LastError = null;
                return;
            }

            ScheduleRetryOrDeadLetter(
                delivery,
                now,
                maxAttempts,
                $"Remote endpoint responded with HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Webhook delivery {DeliveryId} attempt {Attempt} failed.", delivery.Id, delivery.AttemptCount);
            ScheduleRetryOrDeadLetter(delivery, now, maxAttempts, TruncateError(ex.Message));
        }
    }

    private static void ScheduleRetryOrDeadLetter(
        WebhookDelivery delivery,
        DateTime now,
        int maxAttempts,
        string errorMessage)
    {
        delivery.LastError = TruncateError(errorMessage);

        if (delivery.AttemptCount >= maxAttempts)
        {
            delivery.Status = WebhookDeliveryStatus.DeadLetter;
            delivery.NextRetryAtUtc = null;
            return;
        }

        var backoffIndex = Math.Min(delivery.AttemptCount - 1, BackoffSchedule.Length - 1);
        delivery.Status = WebhookDeliveryStatus.Retrying;
        delivery.NextRetryAtUtc = now.Add(BackoffSchedule[backoffIndex]);
    }

    private static string TruncateError(string message)
        => message.Length > 1900 ? message[..1900] : message;
}
