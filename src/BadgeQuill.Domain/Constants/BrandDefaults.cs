namespace BadgeQuill.Domain.Constants;

/// <summary>
/// Single source of truth for default brand identifiers.
/// Runtime overrides come from BrandOptions (appsettings / environment variables).
/// </summary>
public static class BrandDefaults
{
    public const string BrandName = "BadgeQuill";
    public const string CodePrefix = "BQ";
    public const string VerifyBaseUrl = "http://localhost:5173/verify";
    public const string DnsTxtPrefix = "badgequill-verify";
    public const string SupportEmail = "support@kalibreworks.com";
    public const string StudioName = "KalibreWorks";
}
