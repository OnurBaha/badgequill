using System.Text;

namespace BadgeQuill.Core.Text;

public static class TextNormalizer
{
    public static string NormalizeUnicode(string value)
    {
        return value.Trim().Normalize(NormalizationForm.FormC);
    }

    public static string NormalizeEmail(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        return email.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    public static string NormalizeSlug(string slug)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slug);
        return slug.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    public static string NormalizeDomain(string domain)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        var normalized = domain.Trim().ToLowerInvariant();
        if (normalized.StartsWith("https://", StringComparison.Ordinal))
        {
            normalized = normalized["https://".Length..];
        }
        else if (normalized.StartsWith("http://", StringComparison.Ordinal))
        {
            normalized = normalized["http://".Length..];
        }

        var slashIndex = normalized.IndexOf('/');
        if (slashIndex >= 0)
        {
            normalized = normalized[..slashIndex];
        }

        return normalized.TrimEnd('.');
    }
}
