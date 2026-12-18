using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Workers;

public sealed class BatchProcessingWorker(
    IBatchJobQueue queue,
    IServiceScopeFactory scopeFactory,
    IOptions<WorkerOptions> workerOptions,
    ILogger<BatchProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!workerOptions.Value.Enabled)
        {
            logger.LogInformation("BatchProcessingWorker is disabled via configuration.");
            return;
        }

        logger.LogInformation("BatchProcessingWorker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var job = await queue.DequeueAsync(stoppingToken);
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<IBatchCsvProcessor>();
                await processor.ProcessBatchAsync(job, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error while dequeuing or processing a CSV batch job.");
            }
        }
    }
}
