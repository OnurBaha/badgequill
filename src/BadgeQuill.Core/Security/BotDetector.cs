namespace BadgeQuill.Core.Security;

/// <summary>
/// Detects social link-preview crawlers and automated scrapers so verification analytics
/// can distinguish real human verifications from automated unfurl bots.
/// </summary>
public static class BotDetector
{
    private static readonly string[] BotMarkers =
    [
        "linkedinbot",
        "slackbot",
        "whatsapp",
        "facebookexternalhit",
        "facebot",
        "twitterbot",
        "discordbot",
        "telegrambot",
        "googlebot",
        "bingbot",
        "yandexbot",
        "duckduckbot",
        "applebot",
        "baiduspider",
        "crawler",
        "spider",
        "headlesschrome",
        "curl/",
        "wget/",
        "python-requests",
        "postmanruntime"
    ];

    public static bool IsBotUserAgent(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return false;
        }

        foreach (var marker in BotMarkers)
        {
            if (userAgent.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
