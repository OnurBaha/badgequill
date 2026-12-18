namespace BadgeQuill.Application.Abstractions;

/// <summary>
/// Content-addressed storage for tenant visual assets (logos, signer signatures, custom
/// template backgrounds) and queued bulk CSV uploads. Content-addressed SHA-256 filenames
/// ensure replacing a logo or signature never alters historical PDFs.
/// </summary>
public interface IBrandAssetStorageService
{
    Task<StoredFileResult> SaveImageAssetAsync(
        Guid organizationId,
        string category,
        string originalFileName,
        Stream contentStream,
        CancellationToken cancellationToken = default);

    Task<byte[]?> ReadImageAssetBytesAsync(
        string? storageKey,
        CancellationToken cancellationToken = default);

    Task<StoredFileResult> SaveBatchCsvAsync(
        Guid organizationId,
        string originalFileName,
        Stream contentStream,
        CancellationToken cancellationToken = default);

    Task<Stream> OpenBatchCsvReadStreamAsync(
        string storageKey,
        CancellationToken cancellationToken = default);
}
