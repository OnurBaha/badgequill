using System.Security.Cryptography;
using System.Text;

namespace BadgeQuill.Core.Security;

public static class CryptoTokenHelper
{
    /// <summary>
    /// Generates a cryptographically strong URL-safe opaque token (default 512 bits of entropy).
    /// </summary>
    public static string GenerateOpaqueToken(int numBytes = 64)
    {
        var bytes = RandomNumberGenerator.GetBytes(numBytes);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    /// <summary>
    /// Generates an unbiased cryptographically random 6-digit numeric OTP.
    /// </summary>
    public static string GenerateNumericOtp(int digits = 6)
    {
        if (digits is < 4 or > 9)
        {
            throw new ArgumentOutOfRangeException(nameof(digits), "OTP digits must be between 4 and 9.");
        }

        var max = (int)Math.Pow(10, digits);
        var value = RandomNumberGenerator.GetInt32(0, max);
        return value.ToString($"D{digits}");
    }

    public static string ComputeSha256Hex(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(hash);
    }

    public static string ComputeHmacSha256Hex(string input, string secretKey)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(secretKey);

        var keyBytes = Encoding.UTF8.GetBytes(secretKey);
        var inputBytes = Encoding.UTF8.GetBytes(input);
        var mac = HMACSHA256.HashData(keyBytes, inputBytes);
        return Convert.ToHexStringLower(mac);
    }

    public static bool FixedTimeEqualsHex(string leftHex, string rightHex)
    {
        if (string.IsNullOrEmpty(leftHex) || string.IsNullOrEmpty(rightHex))
        {
            return false;
        }

        var leftBytes = Encoding.UTF8.GetBytes(leftHex);
        var rightBytes = Encoding.UTF8.GetBytes(rightHex);
        return leftBytes.Length == rightBytes.Length
            && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}
