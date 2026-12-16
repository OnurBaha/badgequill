using System.Security.Cryptography;
using System.Text;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Options;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Security;

/// <summary>
/// AES-256-GCM authenticated encryption at rest with purpose-bound Associated Authenticated Data (AAD),
/// preventing ciphertext transplantation across domains (e.g. Ed25519 keys vs webhook secrets).
/// </summary>
public sealed class AesGcmSecretProtector(IOptions<CryptoOptions> cryptoOptions) : ISecretProtector
{
    private const string VersionPrefix = "v1:";
    private const int NonceSizeBytes = 12;
    private const int TagSizeBytes = 16;

    public string Protect(string plaintext, string purpose)
    {
        ArgumentException.ThrowIfNullOrEmpty(plaintext);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);

        var key = ResolveMasterKey();
        var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        var ciphertext = new byte[plaintextBytes.Length];
        var tag = new byte[TagSizeBytes];
        var aad = Encoding.UTF8.GetBytes(purpose);

        using var aesGcm = new AesGcm(key, TagSizeBytes);
        aesGcm.Encrypt(nonce, plaintextBytes, ciphertext, tag, aad);

        var combined = new byte[NonceSizeBytes + TagSizeBytes + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, NonceSizeBytes);
        Buffer.BlockCopy(tag, 0, combined, NonceSizeBytes, TagSizeBytes);
        Buffer.BlockCopy(ciphertext, 0, combined, NonceSizeBytes + TagSizeBytes, ciphertext.Length);

        return VersionPrefix + Convert.ToBase64String(combined);
    }

    public string Unprotect(string protectedPayload, string purpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedPayload);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);

        if (!protectedPayload.StartsWith(VersionPrefix, StringComparison.Ordinal))
        {
            throw new CryptographicException("Unsupported encrypted secret format.");
        }

        var combined = Convert.FromBase64String(protectedPayload[VersionPrefix.Length..]);
        if (combined.Length < NonceSizeBytes + TagSizeBytes)
        {
            throw new CryptographicException("Encrypted payload is truncated or corrupted.");
        }

        var nonce = combined.AsSpan(0, NonceSizeBytes);
        var tag = combined.AsSpan(NonceSizeBytes, TagSizeBytes);
        var ciphertext = combined.AsSpan(NonceSizeBytes + TagSizeBytes);
        var plaintext = new byte[ciphertext.Length];
        var aad = Encoding.UTF8.GetBytes(purpose);

        var key = ResolveMasterKey();
        using var aesGcm = new AesGcm(key, TagSizeBytes);
        aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, aad);

        return Encoding.UTF8.GetString(plaintext);
    }

    private byte[] ResolveMasterKey()
    {
        var rawBase64 = cryptoOptions.Value.MasterEncryptionKeyBase64;
        if (string.IsNullOrWhiteSpace(rawBase64))
        {
            throw new InvalidOperationException("Crypto:MasterEncryptionKeyBase64 must be configured.");
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(rawBase64.Trim());
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("Crypto:MasterEncryptionKeyBase64 must be valid Base64.", ex);
        }

        if (key.Length != 32)
        {
            throw new InvalidOperationException("Crypto:MasterEncryptionKeyBase64 must decode to exactly 32 bytes (256 bits).");
        }

        return key;
    }
}
