using System.Security.Cryptography;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Storage;

/// <summary>
/// Content-addressed local storage for visual assets (logos, signer signatures, custom backgrounds)
/// and queued CSV batch imports. Enforces magic-byte MIME validation and path-traversal guards.
/// </summary>
public sealed class LocalBrandAssetStorageService(IOptions<StorageOptions> storageOptions)
    : IBrandAssetStorageService
{
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];

    public async Task<StoredFileResult> SaveImageAssetAsync(
        Guid organizationId,
        string category,
        string originalFileName,
        Stream contentStream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(category);

        var maxBytes = storageOptions.Value.MaxAssetFileBytes > 0
            ? storageOptions.Value.MaxAssetFileBytes
            : 5 * 1024 * 1024;

        var bytes = await ReadWithLimitAsync(contentStream, maxBytes, cancellationToken);
        if (bytes.Length < 8)
        {
            throw new ValidationAppException("File", "Uploaded image is empty or invalid.");
        }

        var (extension, contentType) = SniffAllowedImageType(bytes);
        var sha256Hex = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var safeCategory = SanitizeSegment(category);
        var relativeKey = $"assets/{organizationId:N}/{safeCategory}/{sha256Hex}{extension}";

        var fullPath = ResolveSafeAssetPath(relativeKey);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        if (!File.Exists(fullPath))
        {
            await File.WriteAllBytesAsync(fullPath, bytes, cancellationToken);
        }

        return new StoredFileResult(relativeKey, contentType, bytes.Length, sha256Hex);
    }

    public async Task<byte[]?> ReadImageAssetBytesAsync(
        string? storageKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            return null;
        }

        var fullPath = ResolveSafeAssetPath(storageKey);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        return await File.ReadAllBytesAsync(fullPath, cancellationToken);
    }

    public async Task<StoredFileResult> SaveBatchCsvAsync(
        Guid organizationId,
        string originalFileName,
        Stream contentStream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentStream);

        var maxBytes = storageOptions.Value.MaxCsvFileBytes > 0
            ? storageOptions.Value.MaxCsvFileBytes
            : 10 * 1024 * 1024;

        var bytes = await ReadWithLimitAsync(contentStream, maxBytes, cancellationToken);
        if (bytes.Length == 0)
        {
            throw new ValidationAppException("CsvFile", "Uploaded CSV file is empty.");
        }

        // Reject binary payloads masquerading as CSV
        if (bytes.AsSpan(0, Math.Min(bytes.Length, 512)).Contains((byte)0))
        {
            throw new ValidationAppException("CsvFile", "Uploaded file does not appear to be a valid UTF-8 text CSV.");
        }

        var sha256Hex = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var relativeKey = $"batches/{organizationId:N}/{Guid.CreateVersion7():N}_{sha256Hex[..12]}.csv";

        var fullPath = ResolveSafePrivatePath(relativeKey);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, bytes, cancellationToken);

        return new StoredFileResult(relativeKey, "text/csv", bytes.Length, sha256Hex);
    }

    public Task<Stream> OpenBatchCsvReadStreamAsync(
        string storageKey,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePrivatePath(storageKey);
        if (!File.Exists(fullPath))
        {
            throw new NotFoundAppException("Batch CSV file not found.");
        }

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        return Task.FromResult(stream);
    }

    private string ResolveSafeAssetPath(string relativeKey) =>
        ResolveWithinRoot(
            string.IsNullOrWhiteSpace(storageOptions.Value.AssetRootPath)
                ? "storage/assets"
                : storageOptions.Value.AssetRootPath,
            relativeKey);

    private string ResolveSafePrivatePath(string relativeKey) =>
        ResolveWithinRoot(
            string.IsNullOrWhiteSpace(storageOptions.Value.PrivateRootPath)
                ? "storage/private"
                : storageOptions.Value.PrivateRootPath,
            relativeKey);

    private static string ResolveWithinRoot(string rootConfig, string relativeKey)
    {
        var root = Path.GetFullPath(rootConfig);
        var normalized = relativeKey.Replace('\\', '/').TrimStart('/');
        var candidate = Path.GetFullPath(Path.Combine(root, normalized));

        var rootWithSep = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenAppException("Invalid storage path.", "invalid_storage_path");
        }

        return candidate;
    }

    private static (string Extension, string ContentType) SniffAllowedImageType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(PngMagic))
        {
            return (".png", "image/png");
        }

        if (bytes.StartsWith(JpegMagic))
        {
            return (".jpg", "image/jpeg");
        }

        throw new ValidationAppException("File", "Only PNG and JPEG images are permitted (verified by magic bytes).");
    }

    private static async Task<byte[]> ReadWithLimitAsync(
        Stream source,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        await using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;

        while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                throw new ValidationAppException(
                    "File",
                    $"File exceeds maximum allowed size of {maxBytes / (1024 * 1024)} MB.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return buffer.ToArray();
    }

    private static string SanitizeSegment(string value)
    {
        var chars = value.Trim()
            .ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-')
            .ToArray();

        var cleaned = new string(chars).Trim('-');
        return string.IsNullOrWhiteSpace(cleaned) ? "asset" : cleaned;
    }
}
