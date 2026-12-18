namespace BadgeQuill.Core.Options;

public sealed class WorkerOptions
{
    public const string SectionName = "Workers";

    public bool Enabled { get; set; } = true;
    public int ExpiryReminderIntervalMinutes { get; set; } = 60;
    public int BatchChannelCapacity { get; set; } = 100;
}
