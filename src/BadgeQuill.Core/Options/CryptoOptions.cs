namespace BadgeQuill.Core.Options;

public sealed class CryptoOptions
{
    public const string SectionName = "Crypto";

    public string ActiveHmacKeyId { get; set; } = "bq-hmac-v1";
    public string DocumentHmacKey { get; set; } = string.Empty;

    /// <summary>
    /// Optional historical HMAC keys keyed by SigningKeyId to support seamless key rotation.
    /// </summary>
    public Dictionary<string, string> PreviousHmacKeys { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Base64-encoded 32-byte (256-bit) master key for AES-256-GCM encryption at rest
    /// (used for Ed25519 private keys and outbound webhook signing secrets).
    /// </summary>
    public string MasterEncryptionKeyBase64 { get; set; } = string.Empty;
}
