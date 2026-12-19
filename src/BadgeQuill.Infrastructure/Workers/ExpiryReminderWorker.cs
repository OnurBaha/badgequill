using System.Text.Json;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Workers;

/// <summary>
/// Scans active issued documents with approaching expiration dates using the compact partial index
/// IX_IssuedDocuments_Org_ExpiresAt_Issued and dispatches deduplicated renewal reminders per
/// each organization's configured cadence (default 30 / 7 / 1 days).
/// </summary>
public sealed class ExpiryReminderProcessor(
    IApplicationDbContext dbContext,
    IEmailService emailService,
    IDateTimeProvider dateTimeProvider,
    IWebhookEventEnqueuer? webhookEnqueuer = null) : IExpiryReminderProcessor
{
    private static readonly int[] DefaultCadence = [30, 7, 1];

    public async Task<int> ProcessDueRemindersAsync(CancellationToken cancellationToken = default)
    {
        var now = dateTimeProvider.UtcNowMicrosecondPrecision;
        var maxHorizon = now.AddDays(365);

        var candidates = await dbContext.IssuedDocuments
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .Include(d => d.Organization)
            .Where(d =>
                d.Status == DocumentStatus.Issued &&
                d.ExpiresAtUtc != null &&
                d.ExpiresAtUtc > now &&
                d.ExpiresAtUtc <= maxHorizon)
            .ToListAsync(cancellationToken);

        var remindersDispatched = 0;

        foreach (var doc in candidates)
        {
            var cadence = ParseCadenceDescending(doc.Organization.RenewalReminderDaysJson);
            if (cadence.Length == 0)
            {
                continue;
            }

            var daysRemaining = (int)Math.Ceiling((doc.ExpiresAtUtc!.Value - now).TotalDays);
            var targetStage = ResolveStage(cadence, daysRemaining);

            if (targetStage <= doc.RenewalReminderStage)
            {
                continue;
            }

            var recipientEmail = doc.RecipientEmail;
            if (string.IsNullOrWhiteSpace(recipientEmail))
            {
                recipientEmail = await dbContext.Users
                    .IgnoreQueryFilters([QueryFilterNames.Tenant])
                    .AsNoTracking()
                    .Where(u => u.OrganizationId == doc.OrganizationId && u.Role == UserRole.OrgAdmin && u.IsActive)
                    .Select(u => u.Email)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(recipientEmail))
            {
                await emailService.SendExpiryReminderEmailAsync(
                    recipientEmail,
                    doc.RecipientName,
                    doc.Organization.Name,
                    doc.Title,
                    doc.DocumentCode,
                    doc.ExpiresAtUtc.Value,
                    daysRemaining,
                    cancellationToken);
            }

            doc.RenewalReminderStage = targetStage;
            doc.LastRenewalReminderSentAtUtc = now;

            dbContext.AuditLogs.Add(new AuditLog
            {
                OrganizationId = doc.OrganizationId,
                Action = "RenewalReminderSent",
                EntityType = nameof(IssuedDocument),
                EntityId = doc.Id.ToString(),
                DetailsJson = $$"""{"documentCode":"{{doc.DocumentCode}}","stage":{{targetStage}},"daysRemaining":{{daysRemaining}}}"""
            });

            if (webhookEnqueuer is not null)
            {
                await webhookEnqueuer.EnqueueEventAsync(
                    doc.OrganizationId,
                    WebhookEventTypes.DocumentExpiringSoon,
                    new
                    {
                        documentId = doc.Id,
                        documentCode = doc.DocumentCode,
                        title = doc.Title,
                        recipientName = doc.RecipientName,
                        expiresAtUtc = doc.ExpiresAtUtc,
                        daysRemaining,
                        reminderStage = targetStage
                    },
                    cancellationToken);
            }

            remindersDispatched++;
        }

        if (remindersDispatched > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return remindersDispatched;
    }

    private static int[] ParseCadenceDescending(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return DefaultCadence;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<int[]>(json);
            if (parsed is null || parsed.Length == 0)
            {
                return DefaultCadence;
            }

            return parsed.Where(d => d is >= 1 and <= 365).Distinct().OrderByDescending(d => d).ToArray();
        }
        catch
        {
            return DefaultCadence;
        }
    }

    /// <summary>
    /// Maps days remaining to a 1-based stage index on the descending cadence array.
    /// Example cadence [30, 7, 1]:
    /// - 25 days left -> Stage 1 (30-day window)
    /// - 5 days left  -> Stage 2 (7-day window)
    /// - 1 day left   -> Stage 3 (1-day window)
    /// </summary>
    private static int ResolveStage(int[] descendingThresholds, int daysRemaining)
    {
        var stage = 0;
        for (var i = 0; i < descendingThresholds.Length; i++)
        {
            if (daysRemaining <= descendingThresholds[i])
            {
                stage = i + 1;
            }
        }

        return stage;
    }
}

public sealed class ExpiryReminderWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<WorkerOptions> workerOptions,
    ILogger<ExpiryReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!workerOptions.Value.Enabled)
        {
            logger.LogInformation("ExpiryReminderWorker is disabled via configuration.");
            return;
        }

        var intervalMinutes = workerOptions.Value.ExpiryReminderIntervalMinutes > 0
            ? workerOptions.Value.ExpiryReminderIntervalMinutes
            : 60;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));
        logger.LogInformation("ExpiryReminderWorker started (interval: {IntervalMinutes}m).", intervalMinutes);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<IExpiryReminderProcessor>();
                var sent = await processor.ProcessDueRemindersAsync(stoppingToken);
                if (sent > 0)
                {
                    logger.LogInformation("ExpiryReminderWorker dispatched {Count} renewal reminder(s).", sent);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error while scanning expiring credentials for renewal reminders.");
            }
        }
    }
}
