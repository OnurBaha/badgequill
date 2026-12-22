using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.Auth.Commands;
using BadgeQuill.Application.Features.Auth.Queries;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Enums;
using BadgeQuill.Infrastructure.Security;
using BadgeQuill.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Tests.Auth;

public sealed class AuthFlowBehavioralTests
{
    private static readonly IOptions<JwtOptions> JwtOpts = Options.Create(new JwtOptions
    {
        Issuer = "BadgeQuill.Api",
        Audience = "BadgeQuill.Client",
        SigningKey = "IntegrationTest_BadgeQuill_JwtKey_AtLeast32BytesLong!",
        AccessTokenMinutes = 15,
        RefreshTokenDays = 7
    });

    private static readonly IOptions<SecurityOptions> SecurityOpts = Options.Create(new SecurityOptions
    {
        IpLogPepper = "IntegrationTest_BadgeQuill_Pepper_Secret!",
        OtpLifetimeMinutes = 10,
        OtpMaxAttempts = 5
    });

    private static ApplicationDbContext CreateInMemoryContext(
        string dbName,
        ITenantContext tenantContext,
        IDateTimeProvider dateTimeProvider)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        return new ApplicationDbContext(options, tenantContext, dateTimeProvider);
    }

    [Fact]
    public async Task RegisterLoginRefreshAndReuseDetection_EnforcesFullTokenFamilyRevocation()
    {
        var dbName = $"auth-flow-{Guid.NewGuid():N}";
        var clock = new MutableDateTimeProvider(new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc));
        var anon = new MutableTenantContext();
        var hasher = new Pbkdf2PasswordHasher();
        var jwtService = new JwtTokenService(JwtOpts, clock);
        var ipHashService = new HmacIpHashService(SecurityOpts);

        await using var db = CreateInMemoryContext(dbName, anon, clock);

        // 1. Register organization + OrgAdmin
        var registerHandler = new RegisterOrganizationCommandHandler(db, hasher, jwtService, ipHashService, clock, JwtOpts);
        var registered = await registerHandler.Handle(
            new RegisterOrganizationCommand(
                "Kalibre Akademi",
                "kalibre-akademi",
                "kalibreakademi.com",
                "Selin Kaya",
                "selin@kalibreakademi.com",
                "StrongPass!2026",
                "192.168.1.10",
                "xUnit"),
            CancellationToken.None);

        Assert.NotEmpty(registered.AccessToken);
        Assert.NotEmpty(registered.RefreshToken);
        Assert.Equal("OrgAdmin", registered.User.Role);
        Assert.NotNull(registered.User.OrganizationId);

        // Duplicate email must throw 409 Conflict
        await Assert.ThrowsAsync<ConflictAppException>(() => registerHandler.Handle(
            new RegisterOrganizationCommand(
                "Another Org",
                "another-org",
                null,
                "Other Person",
                "SELIN@kalibreakademi.com",
                "StrongPass!2026"),
            CancellationToken.None));

        // 2. Login with wrong password fails; correct password succeeds
        var loginHandler = new LoginCommandHandler(db, hasher, jwtService, ipHashService, clock, JwtOpts);
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => loginHandler.Handle(
            new LoginCommand("selin@kalibreakademi.com", "WrongPass!2026"),
            CancellationToken.None));

        var loggedIn = await loginHandler.Handle(
            new LoginCommand("selin@kalibreakademi.com", "StrongPass!2026", "10.0.0.5", "xUnit"),
            CancellationToken.None);

        var token1 = loggedIn.RefreshToken;

        // 3. Rotate refresh token (token1 -> token2)
        clock.AdvanceMinutes(5);
        var refreshHandler = new RefreshSessionCommandHandler(db, jwtService, ipHashService, clock, JwtOpts);
        var rotated = await refreshHandler.Handle(
            new RefreshSessionCommand(token1, "10.0.0.5", "xUnit"),
            CancellationToken.None);

        var token2 = rotated.RefreshToken;
        Assert.NotEqual(token1, token2);

        // 4. REUSE ATTACK: Attacker replays already-rotated token1!
        clock.AdvanceMinutes(1);
        var reuseEx = await Assert.ThrowsAsync<UnauthorizedAppException>(() => refreshHandler.Handle(
            new RefreshSessionCommand(token1, "203.0.113.99", "Attacker"),
            CancellationToken.None));

        Assert.Equal("token_reuse_detected", reuseEx.ErrorCode);

        // Legitimate child token2 in the same family MUST now be revoked too!
        var followUpEx = await Assert.ThrowsAsync<UnauthorizedAppException>(() => refreshHandler.Handle(
            new RefreshSessionCommand(token2, "10.0.0.5", "xUnit"),
            CancellationToken.None));

        Assert.Equal("token_reuse_detected", followUpEx.ErrorCode);
    }

    [Fact]
    public async Task CorporateEmailOtp_EnforcesLockout_AndPromotesOrgToDomainVerified_WhenDnsVerified()
    {
        var dbName = $"otp-flow-{Guid.NewGuid():N}";
        var clock = new MutableDateTimeProvider(new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc));
        var tenant = new MutableTenantContext();
        var hasher = new Pbkdf2PasswordHasher();
        var jwtService = new JwtTokenService(JwtOpts, clock);
        var ipHashService = new HmacIpHashService(SecurityOpts);
        var emailCapture = new CapturingEmailService();

        await using var db = CreateInMemoryContext(dbName, tenant, clock);

        var registerHandler = new RegisterOrganizationCommandHandler(db, hasher, jwtService, ipHashService, clock, JwtOpts);
        var registered = await registerHandler.Handle(
            new RegisterOrganizationCommand(
                "Anadolu Kalibrasyon",
                "anadolu-kalibrasyon",
                "anadolukalibrasyon.com",
                "Hakan Yılmaz",
                "hakan@anadolukalibrasyon.com",
                "StrongPass!2026"),
            CancellationToken.None);

        var orgId = registered.User.OrganizationId!.Value;
        var org = await db.Organizations.FirstAsync(o => o.Id == orgId);
        org.DnsVerifiedAtUtc = clock.UtcNowMicrosecondPrecision.AddHours(-1);
        await db.SaveChangesAsync();

        // Act as authenticated OrgAdmin
        tenant.Set(orgId, registered.User.Id, nameof(UserRole.OrgAdmin));

        var sendHandler = new SendCorporateEmailOtpCommandHandler(db, tenant, ipHashService, emailCapture, clock, SecurityOpts);

        // Domain mismatch must fail
        var mismatchEx = await Assert.ThrowsAsync<BusinessRuleAppException>(() => sendHandler.Handle(
            new SendCorporateEmailOtpCommand("hakan@othercompany.com"),
            CancellationToken.None));
        Assert.Equal("corporate_email_domain_mismatch", mismatchEx.ErrorCode);

        // Send valid OTP
        var dispatch = await sendHandler.Handle(
            new SendCorporateEmailOtpCommand("verify@anadolukalibrasyon.com"),
            CancellationToken.None);
        Assert.Equal(5, dispatch.MaxAttempts);
        Assert.NotNull(emailCapture.LastOtpCode);

        var confirmHandler = new ConfirmCorporateEmailOtpCommandHandler(db, tenant, ipHashService, clock, SecurityOpts);

        // 5 failed attempts must lock out the OTP
        var wrongOtp = emailCapture.LastOtpCode == "000000" ? "999999" : "000000";
        for (var i = 0; i < 4; i++)
        {
            var ex = await Assert.ThrowsAsync<BusinessRuleAppException>(() => confirmHandler.Handle(
                new ConfirmCorporateEmailOtpCommand("verify@anadolukalibrasyon.com", wrongOtp),
                CancellationToken.None));
            Assert.Equal("otp_invalid", ex.ErrorCode);
        }

        var lockedEx = await Assert.ThrowsAsync<BusinessRuleAppException>(() => confirmHandler.Handle(
            new ConfirmCorporateEmailOtpCommand("verify@anadolukalibrasyon.com", wrongOtp),
            CancellationToken.None));
        Assert.Equal("otp_locked", lockedEx.ErrorCode);

        // Request a fresh OTP and confirm successfully -> auto-promotes to DomainVerified
        await sendHandler.Handle(new SendCorporateEmailOtpCommand("verify@anadolukalibrasyon.com"), CancellationToken.None);
        var confirmed = await confirmHandler.Handle(
            new ConfirmCorporateEmailOtpCommand("verify@anadolukalibrasyon.com", emailCapture.LastOtpCode!),
            CancellationToken.None);

        Assert.Equal(nameof(TrustTier.DomainVerified), confirmed.TrustTier);
    }

    [Fact]
    public async Task MultiTenantQueryFilter_FailClosedForAnonymous_AndIsolatesOrganizations()
    {
        var dbName = $"tenant-iso-{Guid.NewGuid():N}";
        var clock = new MutableDateTimeProvider(new DateTime(2026, 12, 16, 14, 0, 0, DateTimeKind.Utc));
        var tenant = new MutableTenantContext();
        var hasher = new Pbkdf2PasswordHasher();
        var jwtService = new JwtTokenService(JwtOpts, clock);
        var ipHashService = new HmacIpHashService(SecurityOpts);

        await using var db = CreateInMemoryContext(dbName, tenant, clock);

        var registerHandler = new RegisterOrganizationCommandHandler(db, hasher, jwtService, ipHashService, clock, JwtOpts);
        var orgA = await registerHandler.Handle(
            new RegisterOrganizationCommand("Org A", "org-a", null, "Admin A", "a@orga.com", "StrongPass!2026"),
            CancellationToken.None);
        var orgB = await registerHandler.Handle(
            new RegisterOrganizationCommand("Org B", "org-b", null, "Admin B", "b@orgb.com", "StrongPass!2026"),
            CancellationToken.None);

        // Fail-closed: anonymous context sees 0 users
        Assert.Equal(0, await db.Users.CountAsync());

        // Org A context sees ONLY Org A's user and GetCurrentUserQuery works
        tenant.Set(orgA.User.OrganizationId!.Value, orgA.User.Id, nameof(UserRole.OrgAdmin));
        var visibleToOrgA = await db.Users.AsNoTracking().ToListAsync();
        Assert.Single(visibleToOrgA);
        Assert.Equal(orgA.User.Id, visibleToOrgA[0].Id);

        var meHandler = new GetCurrentUserQueryHandler(db, tenant);
        var me = await meHandler.Handle(new GetCurrentUserQuery(), CancellationToken.None);
        Assert.Equal("a@orga.com", me.Email);
        Assert.Equal("org-a", me.Organization?.Slug);

        // Org B context sees ONLY Org B's user
        tenant.Set(orgB.User.OrganizationId!.Value, orgB.User.Id, nameof(UserRole.OrgAdmin));
        var visibleToOrgB = await db.Users.AsNoTracking().ToListAsync();
        Assert.Single(visibleToOrgB);
        Assert.Equal(orgB.User.Id, visibleToOrgB[0].Id);
    }

    private sealed class MutableTenantContext : ITenantContext
    {
        public Guid? OrganizationId { get; private set; }
        public Guid? UserId { get; private set; }
        public string? Role { get; private set; }
        public bool IsPlatformAdmin => IsAuthenticated && Role == nameof(UserRole.PlatformAdmin);
        public bool IsAuthenticated { get; private set; }

        public void Set(Guid? organizationId, Guid userId, string role)
        {
            OrganizationId = organizationId;
            UserId = userId;
            Role = role;
            IsAuthenticated = true;
        }
    }

    private sealed class MutableDateTimeProvider(DateTime initialUtc) : IDateTimeProvider
    {
        private DateTime _now = initialUtc;
        public DateTime UtcNow => _now;
        public DateTime UtcNowMicrosecondPrecision => DateTimePrecision.TruncateToMicroseconds(_now);
        public void AdvanceMinutes(int minutes) => _now = _now.AddMinutes(minutes);
    }

    private sealed class CapturingEmailService : IEmailService
    {
        public string? LastOtpCode { get; private set; }

        public Task SendCorporateOtpEmailAsync(
            string toEmail,
            string organizationName,
            string otpCode,
            int expiresInMinutes,
            CancellationToken cancellationToken = default)
        {
            LastOtpCode = otpCode;
            return Task.CompletedTask;
        }

        public Task SendExpiryReminderEmailAsync(
            string toEmail,
            string recipientName,
            string organizationName,
            string documentTitle,
            string documentCode,
            DateTime expiresAtUtc,
            int daysRemaining,
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task SendWalletOtpEmailAsync(
            string toEmail,
            string otpCode,
            int expiresInMinutes,
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
