namespace BadgeQuill.Core.Abstractions;

/// <summary>
/// Authenticated encryption at rest (AES-256-GCM) for sensitive material that the server
/// must decrypt for signing (organization Ed25519 private keys, outbound webhook secrets).
/// </summary>
public interface ISecretProtector
{
    string Protect(string plaintext, string purpose);
    string Unprotect(string protectedPayload, string purpose);
}
