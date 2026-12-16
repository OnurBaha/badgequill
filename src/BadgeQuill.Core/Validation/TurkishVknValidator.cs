namespace BadgeQuill.Core.Validation;

/// <summary>
/// Validates Turkish 10-digit Tax Identification Numbers (Vergi Kimlik Numarası — VKN)
/// using the official Gelir İdaresi Başkanlığı modulo-9/modulo-10 checksum algorithm.
/// </summary>
public static class TurkishVknValidator
{
    public static bool IsValid(string? vkn)
    {
        if (string.IsNullOrWhiteSpace(vkn))
        {
            return false;
        }

        var trimmed = vkn.Trim();
        if (trimmed.Length != 10)
        {
            return false;
        }

        Span<int> digits = stackalloc int[10];
        var allZero = true;

        for (var i = 0; i < 10; i++)
        {
            var ch = trimmed[i];
            if (ch < '0' || ch > '9')
            {
                return false;
            }

            digits[i] = ch - '0';
            if (digits[i] != 0)
            {
                allZero = false;
            }
        }

        if (allZero)
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            var v1 = (digits[i] + 10 - (i + 1)) % 10;
            var multiplier = 1 << (9 - i); // 2^9 down to 2^1
            var v2 = (v1 * multiplier) % 9;
            if (v1 != 0 && v2 == 0)
            {
                v2 = 9;
            }

            sum += v2;
        }

        var expectedCheckDigit = (10 - (sum % 10)) % 10;
        return digits[9] == expectedCheckDigit;
    }
}
