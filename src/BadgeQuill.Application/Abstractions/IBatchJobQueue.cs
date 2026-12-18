namespace BadgeQuill.Application.Abstractions;

public sealed record BatchJobMessage(
    Guid BatchId,
    Guid OrganizationId,
    Guid TemplateVersionId,
    Guid CreatedByUserId,
    string CsvStorageKey);

public interface IBatchJobQueue
{
    ValueTask EnqueueAsync(BatchJobMessage job, CancellationToken cancellationToken = default);
    ValueTask<BatchJobMessage> DequeueAsync(CancellationToken cancellationToken);
}

public interface IBatchCsvProcessor
{
    Task ProcessBatchAsync(BatchJobMessage job, CancellationToken cancellationToken = default);
}

public interface IExpiryReminderProcessor
{
    Task<int> ProcessDueRemindersAsync(CancellationToken cancellationToken = default);
}
