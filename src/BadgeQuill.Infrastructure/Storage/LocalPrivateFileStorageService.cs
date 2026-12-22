using System.Security.Cryptography;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Storage;

/// <summary>
/// Stores confidential KYB uploads outside wwwroot with strict magic-byte MIME validation,
/// size enforcement, path-traversal protection, and content-addressed SHA-256 filenames.
/// </summary>
public sealed class LocalPrivateFileStorageService(IOptions<StorageOptions> storageOptions)
    : IPrivateFileStorageService
{
    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];

    public async Task<StoredFileResult> SavePrivateKybFileAsync(
        Guid organizationId,
        string category,
        string originalFileName,
        Stream contentStream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(category);

        var maxBytes = storageOptions.Value.MaxKybFileBytes > 0
            ? storageOptions.Value.MaxKybFileBytes
            : 10 * 1024 * 1024;

        await using var buffer = new MemoryStream();
        await CopyWithLimitAsync(contentStream, buffer, maxBytes, cancellationToken);

        var bytes = buffer.ToArray();
        if (bytes.Length < 8)
        {
            throw new ValidationAppException("File", "Uploaded file is empty or invalid.");
        }

        var (extension, contentType) = SniffAllowedKybFileType(bytes);
        var sha256Hex = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var safeCategory = SanitizeSegment(category);
        var relativeKey = $"kyb/{organizationId:N}/{safeCategory}/{sha256Hex}{extension}";

        var fullPath = ResolveSafePath(relativeKey);
        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);

        if (!File.Exists(fullPath))
        {
            await File.WriteAllBytesAsync(fullPath, bytes, cancellationToken);
        }

        return new StoredFileResult(relativeKey, contentType, bytes.Length, sha256Hex);
    }

    public Task<RetrievedPrivateFile> OpenPrivateFileAsync(
        string storageKey,
        string downloadFileName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            throw new NotFoundAppException("Requested file does not exist.");
        }

        var fullPath = ResolveSafePath(storageKey);
        if (!File.Exists(fullPath))
        {
            throw new NotFoundAppException("Requested file was not found in private storage.");
        }

        var extension = Path.GetExtension(fullPath).ToLowerInvariant();
        var contentType = extension switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        var safeFileName = string.IsNullOrWhiteSpace(downloadFileName)
            ? $"document{extension}"
            : $"{SanitizeSegment(downloadFileName)}{extension}";

        return Task.FromResult(new RetrievedPrivateFile(stream, contentType, safeFileName));
    }

    private string ResolveSafePath(string relativeKey)
    {
        var root = Path.GetFullPath(
            string.IsNullOrWhiteSpace(storageOptions.Value.PrivateRootPath)
                ? "storage/private"
                : storageOptions.Value.PrivateRootPath);

        var normalizedRelative = relativeKey.Replace('\\', '/').TrimStart('/');
        var candidate = Path.GetFullPath(Path.Combine(root, normalizedRelative));

        var rootWithSep = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenAppException("Invalid storage path.", "invalid_storage_path");
        }

        return candidate;
    }

    private static (string Extension, string ContentType) SniffAllowedKybFileType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(PdfMagic))
        {
            return (".pdf", "application/pdf");
        }

        if (bytes.StartsWith(PngMagic))
        {
            return (".png", "image/png");
        }

        if (bytes.StartsWith(JpegMagic))
        {
            return (".jpg", "image/jpeg");
        }

        throw new ValidationAppException(
            "File",
            "Only PDF, PNG, and JPEG files are permitted (verified by file signature).");
    }

    private static async Task CopyWithLimitAsync(
        Stream source,
        Stream destination,
        long maxBytes,
        CancellationToken cancellationToken)
    {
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

            await destination.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
    }

    private static string SanitizeSegment(string value)
    {
        var chars = value.Trim()
            .ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-')
            .ToArray();

        var cleaned = new string(chars).Trim('-');
        return string.IsNullOrWhiteSpace(cleaned) ? "file" : cleaned;
    }
}
