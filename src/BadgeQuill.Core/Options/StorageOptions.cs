namespace BadgeQuill.Core.Options;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>
    /// Directory outside wwwroot where confidential KYB files (Vergi Levhası, Yetki Belgesi) are stored.
    /// </summary>
    public string PrivateRootPath { get; set; } = "storage/private";
    public string AssetRootPath { get; set; } = "storage/assets";

    public long MaxKybFileBytes { get; set; } = 10 * 1024 * 1024;
    public long MaxAssetFileBytes { get; set; } = 5 * 1024 * 1024;
    public long MaxCsvFileBytes { get; set; } = 10 * 1024 * 1024;
}
