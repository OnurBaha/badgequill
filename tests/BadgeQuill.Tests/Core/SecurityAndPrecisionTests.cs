using BadgeQuill.Core.Security;
using BadgeQuill.Core.Text;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Entities;

namespace BadgeQuill.Tests.Core;

public sealed class SecurityAndPrecisionTests
{
    [Fact]
    public void Pbkdf2PasswordHasher_UsesStrongIterations_UniqueSalt_AndVerifiesCorrectly()
    {
        var hasher = new Pbkdf2PasswordHasher();

        var first = hasher.HashPassword("StrongPass!2026");
        var second = hasher.HashPassword("StrongPass!2026");

        Assert.True(first.Iterations >= 210_000);
        Assert.Equal(32, first.Salt.Length);
        Assert.Equal(64, first.Hash.Length);
        Assert.NotEqual(first.Salt, second.Salt);
        Assert.NotEqual(first.Hash, second.Hash);

        Assert.True(hasher.VerifyPassword("StrongPass!2026", first.Hash, first.Salt, first.Iterations));
        Assert.False(hasher.VerifyPassword("WrongPass!2026", first.Hash, first.Salt, first.Iterations));
    }

    [Fact]
    public void TruncateToMicroseconds_StripsSubMicrosecondTicks_ToMatchPostgreSqlTimestamptz()
    {
        var ticksWithSubMicro = new DateTime(2026, 12, 13, 10, 20, 30, DateTimeKind.Utc).Ticks + 123_4567;
        var original = new DateTime(ticksWithSubMicro, DateTimeKind.Utc);

        var truncated = DateTimePrecision.TruncateToMicroseconds(original);

        Assert.Equal(DateTimeKind.Utc, truncated.Kind);
        Assert.Equal(0, truncated.Ticks % 10);
        Assert.Equal(original.Ticks - 7, truncated.Ticks);
    }

    [Fact]
    public void TextNormalizer_NormalizesUnicodeNfc_EmailAndDomain()
    {
        // Decomposed Unicode (NFD) vs Precomposed (NFC)
        const string decomposed = "Go\u0308kc\u0327e";
        const string precomposed = "Gökçe";

        Assert.Equal(precomposed, TextNormalizer.NormalizeUnicode(decomposed));
        Assert.Equal("info@kalibreakademi.com", TextNormalizer.NormalizeEmail("  INFO@KalibreAkademi.com "));
        Assert.Equal("kalibreakademi.com", TextNormalizer.NormalizeDomain("https://KalibreAkademi.com/verify/"));
    }

    [Fact]
    public void BaseEntity_GeneratesUuidV7PrimaryKeys()
    {
        var org = new Organization();

        Assert.NotEqual(Guid.Empty, org.Id);
        Assert.Equal(7, org.Id.Version);
    }
}
