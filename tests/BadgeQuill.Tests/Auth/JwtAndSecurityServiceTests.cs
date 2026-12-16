using System.IdentityModel.Tokens.Jwt;
using System.Text;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using BadgeQuill.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace BadgeQuill.Tests.Auth;

public sealed class JwtAndSecurityServiceTests
{
    private const string TestSigningKey = "UnitTest_BadgeQuill_SigningKey_AtLeast32BytesLong!";
    private const string TestPepper = "UnitTest_BadgeQuill_ServerPepper_Secret!";

    [Fact]
    public void JwtTokenService_CreatesValidSignedToken_WithTenantAndRoleClaims()
    {
        var jwtOptions = Options.Create(new JwtOptions
        {
            Issuer = "BadgeQuill.Api",
            Audience = "BadgeQuill.Client",
            SigningKey = TestSigningKey,
            AccessTokenMinutes = 15
        });

        var fixedNow = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        var service = new JwtTokenService(jwtOptions, new FixedDateTimeProvider(fixedNow));

        var orgId = Guid.CreateVersion7();
        var user = new User
        {
            OrganizationId = orgId,
            FullName = "Selin Kaya",
            Email = "selin@kalibreakademi.com",
            Role = UserRole.OrgAdmin
        };

        var result = service.CreateAccessToken(user);

        Assert.NotEmpty(result.Token);
        Assert.Equal(fixedNow.AddMinutes(15), result.ExpiresAtUtc);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = handler.ValidateToken(
            result.Token,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = "BadgeQuill.Api",
                ValidateAudience = true,
                ValidAudience = "BadgeQuill.Client",
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningKey)),
                ValidateLifetime = false
            },
            out _);

        Assert.Equal(user.Id.ToString(), principal.FindFirst(CustomClaimTypes.UserId)?.Value);
        Assert.Equal(orgId.ToString(), principal.FindFirst(CustomClaimTypes.OrganizationId)?.Value);
        Assert.Equal("OrgAdmin", principal.FindFirst(CustomClaimTypes.Role)?.Value);
        Assert.Equal("selin@kalibreakademi.com", principal.FindFirst(CustomClaimTypes.Email)?.Value);
    }

    [Fact]
    public void JwtTokenService_OmitsOrganizationClaim_ForPlatformAdmin_AndRejectsWeakKey()
    {
        var strongService = new JwtTokenService(
            Options.Create(new JwtOptions
            {
                Issuer = "BadgeQuill.Api",
                Audience = "BadgeQuill.Client",
                SigningKey = TestSigningKey,
                AccessTokenMinutes = 15
            }),
            new FixedDateTimeProvider(DateTime.UtcNow));

        var admin = new User
        {
            OrganizationId = null,
            FullName = "Platform Admin",
            Email = "admin@kalibreworks.com",
            Role = UserRole.PlatformAdmin
        };

        var token = strongService.CreateAccessToken(admin);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.Token);
        Assert.Null(jwt.Claims.FirstOrDefault(c => c.Type == CustomClaimTypes.OrganizationId));

        var weakService = new JwtTokenService(
            Options.Create(new JwtOptions { SigningKey = "short-key" }),
            new FixedDateTimeProvider(DateTime.UtcNow));

        Assert.Throws<InvalidOperationException>(() => weakService.CreateAccessToken(admin));
    }

    [Fact]
    public void HmacIpHashService_NormalizesIpv4MappedIpv6_AndEnforcesDomainSeparation()
    {
        var service = new HmacIpHashService(Options.Create(new SecurityOptions { IpLogPepper = TestPepper }));

        var ipv4Hash = service.HashIpAddress("192.168.10.25");
        var mappedIpv6Hash = service.HashIpAddress("::ffff:192.168.10.25");

        Assert.NotNull(ipv4Hash);
        Assert.Equal(ipv4Hash, mappedIpv6Hash);
        Assert.NotEqual(CryptoTokenHelper.ComputeSha256Hex("192.168.10.25"), ipv4Hash);

        var otpHash = service.ComputeKeyedHash("id123:482910", "corporate-email-otp");
        Assert.True(service.VerifyKeyedHash("id123:482910", "corporate-email-otp", otpHash));
        Assert.False(service.VerifyKeyedHash("id123:482910", "different-purpose", otpHash));
        Assert.False(service.VerifyKeyedHash("id123:000000", "corporate-email-otp", otpHash));
    }

    [Theory]
    [InlineData("user@gmail.com", true)]
    [InlineData("user@OUTLOOK.COM.TR", true)]
    [InlineData("user@hotmail.com", true)]
    [InlineData("user@temp-mail.org", true)]
    [InlineData("selin@kalibreakademi.com", false)]
    [InlineData("info@anadolukalibrasyon.com.tr", false)]
    public void FreeEmailBlocklist_BlocksConsumerProviders_AndAllowsCorporateDomains(string email, bool expectedBlocked)
    {
        Assert.Equal(expectedBlocked, FreeEmailBlocklist.IsFreeOrDisposableEmail(email));
    }

    private sealed class FixedDateTimeProvider(DateTime utcNow) : IDateTimeProvider
    {
        public DateTime UtcNow => utcNow;
        public DateTime UtcNowMicrosecondPrecision => DateTimePrecision.TruncateToMicroseconds(utcNow);
    }
}
