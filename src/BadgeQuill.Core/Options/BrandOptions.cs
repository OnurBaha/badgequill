namespace BadgeQuill.Core.Options;

public sealed class BrandOptions
{
    public const string SectionName = "Brand";

    public string BrandName { get; set; } = string.Empty;
    public string CodePrefix { get; set; } = string.Empty;
    public string VerifyBaseUrl { get; set; } = string.Empty;
    public string DnsTxtPrefix { get; set; } = string.Empty;
    public string SupportEmail { get; set; } = string.Empty;
    public string StudioName { get; set; } = string.Empty;
}
