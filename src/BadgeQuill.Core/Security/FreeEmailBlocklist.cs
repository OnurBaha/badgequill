namespace BadgeQuill.Core.Security;

/// <summary>
/// Blocks free consumer and disposable email providers during corporate domain verification (Tier 1).
/// </summary>
public static class FreeEmailBlocklist
{
    private static readonly HashSet<string> BlockedDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmail.com",
        "googlemail.com",
        "outlook.com",
        "outlook.com.tr",
        "hotmail.com",
        "hotmail.com.tr",
        "live.com",
        "msn.com",
        "yahoo.com",
        "yahoo.com.tr",
        "ymail.com",
        "icloud.com",
        "me.com",
        "mac.com",
        "proton.me",
        "protonmail.com",
        "yandex.com",
        "yandex.com.tr",
        "yandex.ru",
        "mail.ru",
        "mynet.com",
        "aol.com",
        "gmx.com",
        "gmx.net",
        "zoho.com",
        "fastmail.com",
        "tutanota.com",
        "tuta.io",
        "mailinator.com",
        "guerrillamail.com",
        "tempmail.com",
        "temp-mail.org",
        "10minutemail.com",
        "yopmail.com",
        "trashmail.com"
    };

    public static bool IsFreeOrDisposableEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return true;
        }

        var domain = ExtractDomain(email);
        return string.IsNullOrEmpty(domain) || BlockedDomains.Contains(domain);
    }

    public static string ExtractDomain(string email)
    {
        var atIndex = email.LastIndexOf('@');
        if (atIndex <= 0 || atIndex == email.Length - 1)
        {
            return string.Empty;
        }

        return email[(atIndex + 1)..].Trim().ToLowerInvariant();
    }
}
