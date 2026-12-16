namespace BadgeQuill.Core.Abstractions;

/// <summary>
/// Computes privacy-safe keyed HMAC-SHA256 hashes for client IP addresses and short codes
/// using a server-side secret pepper (KVKK/GDPR compliant, resistant to IPv4 rainbow tables).
/// </summary>
public interface IIpHashService
{
    string? HashIpAddress(string? ipAddress);
    string ComputeKeyedHash(string input, string domainPurpose);
    bool VerifyKeyedHash(string input, string domainPurpose, string expectedHexHash);
}
