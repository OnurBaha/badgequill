namespace BadgeQuill.Core.Options;

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public string IpLogPepper { get; set; } = string.Empty;
    public int OtpLifetimeMinutes { get; set; } = 10;
    public int OtpMaxAttempts { get; set; } = 5;
}
