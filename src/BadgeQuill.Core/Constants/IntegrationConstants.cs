namespace BadgeQuill.Core.Constants;

public static class WebhookEventTypes
{
    public const string DocumentIssued = "document.issued";
    public const string DocumentRevoked = "document.revoked";
    public const string DocumentRenewed = "document.renewed";
    public const string DocumentExpiringSoon = "document.expiring_soon";
    public const string DocumentVerified = "document.verified";
    public const string WebhookTest = "webhook.test";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        DocumentIssued,
        DocumentRevoked,
        DocumentRenewed,
        DocumentExpiringSoon,
        DocumentVerified,
        WebhookTest
    };
}

public static class ApiKeyScopes
{
    public const string DocumentsRead = "documents:read";
    public const string DocumentsWrite = "documents:write";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        DocumentsRead,
        DocumentsWrite
    };
}
