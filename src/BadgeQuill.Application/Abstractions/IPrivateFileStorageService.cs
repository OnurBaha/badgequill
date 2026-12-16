namespace BadgeQuill.Application.Abstractions;

public sealed record StoredFileResult(
    string StorageKey,
    string ContentType,
    long SizeBytes,
    string Sha256Hex);

public sealed record RetrievedPrivateFile(
    Stream ContentStream,
    string ContentType,
    string DownloadFileName);

public interface IPrivateFileStorageService
{
    Task<StoredFileResult> SavePrivateKybFileAsync(
        Guid organizationId,
        string category,
        string originalFileName,
        Stream contentStream,
        CancellationToken cancellationToken = default);

    Task<RetrievedPrivateFile> OpenPrivateFileAsync(
        string storageKey,
        string downloadFileName,
        CancellationToken cancellationToken = default);
}
