namespace BadgeQuill.Core.Options;

public sealed class WebhookOptions
{
    public const string SectionName = "Webhooks";

    public bool AllowInsecureHttp { get; set; }
    public int MaxDeliveryAttempts { get; set; } = 5;
    public int DispatchTimeoutSeconds { get; set; } = 10;
    public int PollIntervalSeconds { get; set; } = 10;
    public int BatchSize { get; set; } = 25;
}
