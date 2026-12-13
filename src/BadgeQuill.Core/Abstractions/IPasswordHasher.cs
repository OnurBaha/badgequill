namespace BadgeQuill.Core.Abstractions;

public sealed record PasswordHashResult(byte[] Hash, byte[] Salt, int Iterations);

public interface IPasswordHasher
{
    PasswordHashResult HashPassword(string plainPassword);
    bool VerifyPassword(string plainPassword, byte[] hash, byte[] salt, int iterations);
}
