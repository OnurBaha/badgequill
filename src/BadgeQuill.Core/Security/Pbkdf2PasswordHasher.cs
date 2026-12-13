using System.Security.Cryptography;
using System.Text;
using BadgeQuill.Core.Abstractions;

namespace BadgeQuill.Core.Security;

public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    public const int DefaultIterations = 210_000;
    private const int SaltSizeBytes = 32;
    private const int HashSizeBytes = 64;

    public PasswordHashResult HashPassword(string plainPassword)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plainPassword);

        var salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(plainPassword),
            salt,
            DefaultIterations,
            HashAlgorithmName.SHA512,
            HashSizeBytes);

        return new PasswordHashResult(hash, salt, DefaultIterations);
    }

    public bool VerifyPassword(string plainPassword, byte[] hash, byte[] salt, int iterations)
    {
        if (string.IsNullOrEmpty(plainPassword) || hash.Length == 0 || salt.Length == 0 || iterations <= 0)
        {
            return false;
        }

        var computed = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(plainPassword),
            salt,
            iterations,
            HashAlgorithmName.SHA512,
            hash.Length);

        return CryptographicOperations.FixedTimeEquals(computed, hash);
    }
}
