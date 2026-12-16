using System.Security.Cryptography;

namespace BadgeQuill.Core.Security;

/// <summary>
/// Generates unpredictable public verification codes in the format `{Prefix}-{YYYY}-{8-Char-Crockford-Base32}`.
/// Crockford Base32 omits visually ambiguous characters (I, L, O, U) and provides 40 bits of entropy per year.
/// </summary>
public static class CrockfordCodeGenerator
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int RandomCharCount = 8;

    public static string Generate(string codePrefix, int year)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codePrefix);

        var normalizedPrefix = codePrefix.Trim().ToUpperInvariant();
        Span<char> randomPart = stackalloc char[RandomCharCount];

        for (var i = 0; i < RandomCharCount; i++)
        {
            randomPart[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return $"{normalizedPrefix}-{year}-{new string(randomPart)}";
    }
}
