using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Webhooks;

public sealed class WebhookDispatcherWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<WorkerOptions> workerOptions,
    IOptions<WebhookOptions> webhookOptions,
    ILogger<WebhookDispatcherWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!workerOptions.Value.Enabled)
        {
            logger.LogInformation("WebhookDispatcherWorker is disabled via configuration.");
            return;
        }

        var pollSeconds = webhookOptions.Value.PollIntervalSeconds > 0
            ? webhookOptions.Value.PollIntervalSeconds
            : 10;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(pollSeconds));
        logger.LogInformation("WebhookDispatcherWorker started (poll interval: {PollSeconds}s).", pollSeconds);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<IWebhookDispatcherProcessor>();
                await processor.DispatchPendingDeliveriesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error while dispatching outbox webhook deliveries.");
            }
        }
    }
}
