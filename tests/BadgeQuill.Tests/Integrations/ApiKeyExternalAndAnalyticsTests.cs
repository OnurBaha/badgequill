using System.Text.Encodings.Web;
using BadgeQuill.Application.Features.Analytics;
using BadgeQuill.Application.Features.ExternalApi;
using BadgeQuill.Application.Features.Integrations;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Constants;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using BadgeQuill.Infrastructure.Security;
using BadgeQuill.Infrastructure.Webhooks;
using BadgeQuill.Persistence;
using BadgeQuill.WebAPI.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Tests.Integrations;

public sealed class ApiKeyExternalAndAnalyticsTests
{
    private static readonly IOptions<BrandOptions> BrandOpts = Options.Create(new BrandOptions
    {
        BrandName = BrandDefaults.BrandName,
        CodePrefix = BrandDefaults.CodePrefix,
        VerifyBaseUrl = "https://verify.badgequill.test",
        DnsTxtPrefix = BrandDefaults.DnsTxtPrefix
    });

    private static readonly IOptions<SecurityOptions> SecurityOpts = Options.Create(new SecurityOptions
    {
        IpLogPepper = "UnitTest_IntegrationSuite_Pepper_2026!"
    });

    private static readonly IOptions<CryptoOptions> CryptoOpts = Options.Create(new CryptoOptions
    {
        ActiveHmacKeyId = "bq-hmac-v1",
        DocumentHmacKey = "UnitTest_IntegrationSuite_DocumentHmacKey_32Bytes!",
        MasterEncryptionKeyBase64 = Convert.ToBase64String(Enumerable.Range(40, 32).Select(i => (byte)i).ToArray())
    });

    [Fact]
    public async Task ApiKeyLifecycle_AuthenticationHandler_AndExternalTenantIsolation_WorkEndToEnd()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc));
        var tenant = new MutableTenantContext();
        var ipHash = new HmacIpHashService(SecurityOpts);
        var protector = new AesGcmSecretProtector(CryptoOpts);
        var crypto = new DocumentCryptoService(CryptoOpts, BrandOpts, protector, clock);
        var codeGen = new BrandDocumentCodeGenerator(BrandOpts, clock);

        var dbOpts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"apikey-ext-{Guid.NewGuid():N}")
            .Options;

        await using var db = new ApplicationDbContext(dbOpts, tenant, clock);

        // Seed 2 tenants (Org A and Org B)
        var orgA = new Organization { Name = "Org A", Slug = "org-a" };
        var orgB = new Organization { Name = "Org B", Slug = "org-b" };
        var adminA = CreateUser(orgA.Id, "Admin A", "a@orga.com", UserRole.OrgAdmin);
        var adminB = CreateUser(orgB.Id, "Admin B", "b@orgb.com", UserRole.OrgAdmin);

        var tplA = new DocumentTemplate { OrganizationId = orgA.Id, Name = "Template A", DefaultValidityDays = 365 };
        var verA = new DocumentTemplateVersion { OrganizationId = orgA.Id, TemplateId = tplA.Id, VersionNumber = 1 };
        var tplB = new DocumentTemplate { OrganizationId = orgB.Id, Name = "Template B" };
        var verB = new DocumentTemplateVersion { OrganizationId = orgB.Id, TemplateId = tplB.Id, VersionNumber = 1 };

        db.Organizations.AddRange(orgA, orgB);
        db.Users.AddRange(adminA, adminB);
        db.DocumentTemplates.AddRange(tplA, tplB);
        db.DocumentTemplateVersions.AddRange(verA, verB);
        await db.SaveChangesAsync();

        // 1. Org A creates an API key -> stored as SHA-256 hash ONLY
        tenant.Set(orgA.Id, adminA.Id, nameof(UserRole.OrgAdmin));
        var createKeyHandler = new CreateApiKeyCommandHandler(db, tenant, ipHash, clock, BrandOpts);
        var createdKey = await createKeyHandler.Handle(
            new CreateApiKeyCommand("CI/CD Integration", [ApiKeyScopes.DocumentsRead, ApiKeyScopes.DocumentsWrite]),
            CancellationToken.None);

        Assert.StartsWith("bq_live_", createdKey.PlainTextKey);

        var storedKey = await db.ApiKeys.AsNoTracking().FirstAsync(k => k.Id == createdKey.ApiKey.Id);
        Assert.Equal(CryptoTokenHelper.ComputeSha256Hex(createdKey.PlainTextKey), storedKey.KeyHash);
        Assert.DoesNotContain(createdKey.PlainTextKey, storedKey.KeyPrefix);

        // 2. Authenticate HTTP request via X-Api-Key handler
        var authResult = await RunApiKeyAuthAsync(db, clock, createdKey.PlainTextKey);
        Assert.True(authResult.Succeeded);
        Assert.Equal(orgA.Id.ToString(), authResult.Principal!.FindFirst(CustomClaimTypes.OrganizationId)?.Value);
        Assert.Contains(authResult.Principal.Claims, c => c.Type == ApiKeyAuthenticationDefaults.ScopeClaimType && c.Value == ApiKeyScopes.DocumentsWrite);

        // 3. External API issues document for Org A using Template A -> succeeds and signs document
        var enqueuer = new WebhookEventEnqueuer(db, clock);
        var extIssueHandler = new ExternalIssueDocumentCommandHandler(db, tenant, codeGen, crypto, enqueuer, ipHash, clock, BrandOpts);
        var issued = await extIssueHandler.Handle(
            new ExternalIssueDocumentCommand(
                tplA.Id,
                "Programmatic Certificate",
                "Canan Öztürk",
                "canan@example.com",
                null,
                """{"courseHours":24}""",
                "https://api.badgequill.test"),
            CancellationToken.None);

        Assert.Equal(nameof(DocumentStatus.Issued), issued.Status);
        Assert.NotNull(issued.PayloadSha256);

        // 4. Cross-Tenant Isolation: Org A's API key CANNOT issue using Org B's template!
        await Assert.ThrowsAsync<NotFoundAppException>(() => extIssueHandler.Handle(
            new ExternalIssueDocumentCommand(
                tplB.Id,
                "Cross Tenant Attack",
                "Attacker",
                null,
                null,
                null,
                "https://api.badgequill.test"),
            CancellationToken.None));

        // 5. Revoke API key -> authentication immediately fails!
        var revokeKeyHandler = new RevokeApiKeyCommandHandler(db, tenant, ipHash);
        await revokeKeyHandler.Handle(new RevokeApiKeyCommand(createdKey.ApiKey.Id), CancellationToken.None);

        var revokedAuthResult = await RunApiKeyAuthAsync(db, clock, createdKey.PlainTextKey);
        Assert.False(revokedAuthResult.Succeeded);
    }

    [Fact]
    public async Task AnalyticsOverview_ComputesAccurateKpis_HumanVsBotTrends_AndEnforcesTenantIsolation()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc));
        var tenant = new MutableTenantContext();

        var dbOpts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"analytics-{Guid.NewGuid():N}")
            .Options;

        await using var db = new ApplicationDbContext(dbOpts, tenant, clock);

        var orgA = new Organization { Name = "Org A", Slug = "org-a" };
        var orgB = new Organization { Name = "Org B", Slug = "org-b" };
        var userA = CreateUser(orgA.Id, "Admin A", "a@orga.com", UserRole.OrgAdmin);
        var userB = CreateUser(orgB.Id, "Admin B", "b@orgb.com", UserRole.OrgAdmin);
        var tplA = new DocumentTemplate { OrganizationId = orgA.Id, Name = "Tpl A" };
        var verA = new DocumentTemplateVersion { OrganizationId = orgA.Id, TemplateId = tplA.Id, VersionNumber = 1 };
        var tplB = new DocumentTemplate { OrganizationId = orgB.Id, Name = "Tpl B" };
        var verB = new DocumentTemplateVersion { OrganizationId = orgB.Id, TemplateId = tplB.Id, VersionNumber = 1 };

        var docValidExpiring = new IssuedDocument
        {
            OrganizationId = orgA.Id,
            TemplateVersionId = verA.Id,
            CreatedByUserId = userA.Id,
            DocumentCode = "BQ-2026-ANA00001",
            Category = DocumentCategory.HrDocument,
            Title = "İSG Belgesi",
            RecipientName = "Ali",
            IssuedAtUtc = clock.UtcNow.AddDays(-350),
            ExpiresAtUtc = clock.UtcNow.AddDays(10), // Expiring within 30 days
            Status = DocumentStatus.Issued
        };

        var docExpired = new IssuedDocument
        {
            OrganizationId = orgA.Id,
            TemplateVersionId = verA.Id,
            CreatedByUserId = userA.Id,
            DocumentCode = "BQ-2025-ANA00002",
            Category = DocumentCategory.Certificate,
            Title = "Old Cert",
            RecipientName = "Veli",
            IssuedAtUtc = clock.UtcNow.AddDays(-400),
            ExpiresAtUtc = clock.UtcNow.AddDays(-5),
            Status = DocumentStatus.Issued
        };

        var docRevoked = new IssuedDocument
        {
            OrganizationId = orgA.Id,
            TemplateVersionId = verA.Id,
            CreatedByUserId = userA.Id,
            DocumentCode = "BQ-2026-ANA00003",
            Category = DocumentCategory.Authorization,
            Title = "Dealer",
            RecipientName = "Bayi",
            IssuedAtUtc = clock.UtcNow.AddDays(-20),
            Status = DocumentStatus.Revoked,
            RevokedAtUtc = clock.UtcNow.AddDays(-1)
        };

        var docPending = new IssuedDocument
        {
            OrganizationId = orgA.Id,
            TemplateVersionId = verA.Id,
            CreatedByUserId = userA.Id,
            DocumentCode = "BQ-2026-ANA00004",
            Category = DocumentCategory.Certificate,
            Title = "Pending Cert",
            RecipientName = "Ayşe",
            Status = DocumentStatus.PendingApproval
        };

        // Another tenant's doc that MUST NEVER bleed into Org A analytics
        var docOtherOrg = new IssuedDocument
        {
            OrganizationId = orgB.Id,
            TemplateVersionId = verB.Id,
            CreatedByUserId = userB.Id,
            DocumentCode = "BQ-2026-ORGB0001",
            Category = DocumentCategory.WarrantyService,
            Title = "Org B Secret",
            RecipientName = "Hidden",
            IssuedAtUtc = clock.UtcNow.AddDays(-1),
            Status = DocumentStatus.Issued
        };

        db.Organizations.AddRange(orgA, orgB);
        db.Users.AddRange(userA, userB);
        db.DocumentTemplates.AddRange(tplA, tplB);
        db.DocumentTemplateVersions.AddRange(verA, verB);
        db.IssuedDocuments.AddRange(docValidExpiring, docExpired, docRevoked, docPending, docOtherOrg);

        db.VerificationLogs.AddRange(
            new VerificationLog { IssuedDocumentId = docValidExpiring.Id, OrganizationId = orgA.Id, AttemptedCode = docValidExpiring.DocumentCode, VerifiedAtUtc = clock.UtcNow.AddDays(-2), ResultStatus = VerificationResultStatus.Valid, IsBotSuspected = false },
            new VerificationLog { IssuedDocumentId = docValidExpiring.Id, OrganizationId = orgA.Id, AttemptedCode = docValidExpiring.DocumentCode, VerifiedAtUtc = clock.UtcNow.AddDays(-1), ResultStatus = VerificationResultStatus.Valid, IsBotSuspected = false },
            new VerificationLog { IssuedDocumentId = docValidExpiring.Id, OrganizationId = orgA.Id, AttemptedCode = docValidExpiring.DocumentCode, VerifiedAtUtc = clock.UtcNow.AddDays(-1), ResultStatus = VerificationResultStatus.Valid, IsBotSuspected = true },
            new VerificationLog { IssuedDocumentId = docOtherOrg.Id, OrganizationId = orgB.Id, AttemptedCode = docOtherOrg.DocumentCode, VerifiedAtUtc = clock.UtcNow.AddDays(-1), ResultStatus = VerificationResultStatus.Valid, IsBotSuspected = false });

        await db.SaveChangesAsync();

        tenant.Set(orgA.Id, userA.Id, nameof(UserRole.OrgAdmin));
        var handler = new GetAnalyticsOverviewQueryHandler(db, clock);
        var overview = await handler.Handle(new GetAnalyticsOverviewQuery(TrendDays: 14), CancellationToken.None);

        Assert.Equal(4, overview.Kpis.TotalDocuments); // Excludes Org B's document!
        Assert.Equal(1, overview.Kpis.ActiveValidDocuments);
        Assert.Equal(1, overview.Kpis.ExpiredDocuments);
        Assert.Equal(1, overview.Kpis.RevokedDocuments);
        Assert.Equal(1, overview.Kpis.PendingApprovalDocuments);
        Assert.Equal(1, overview.Kpis.ExpiringWithin30Days);
        Assert.Equal(2, overview.Kpis.HumanScansLast30Days);
        Assert.Equal(1, overview.Kpis.BotScansLast30Days);
        Assert.Equal(14, overview.DailyScanTrend.Count);
        Assert.Single(overview.TopVerifiedDocuments);
        Assert.Equal(docValidExpiring.DocumentCode, overview.TopVerifiedDocuments[0].DocumentCode);
        Assert.Single(overview.ExpiringSoonDocuments);
    }

    private static async Task<AuthenticateResult> RunApiKeyAuthAsync(
        ApplicationDbContext db,
        IDateTimeProvider clock,
        string apiKeyHeaderValue)
    {
        var optionsMonitor = new StaticOptionsMonitor<AuthenticationSchemeOptions>(new AuthenticationSchemeOptions());
        var handler = new ApiKeyAuthenticationHandler(
            optionsMonitor,
            NullLoggerFactory.Instance,
            UrlEncoder.Default,
            db,
            clock);

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers[ApiKeyAuthenticationDefaults.HeaderName] = apiKeyHeaderValue;

        var scheme = new AuthenticationScheme(
            ApiKeyAuthenticationDefaults.Scheme,
            ApiKeyAuthenticationDefaults.Scheme,
            typeof(ApiKeyAuthenticationHandler));

        await handler.InitializeAsync(scheme, httpContext);
        return await handler.AuthenticateAsync();
    }

    private static User CreateUser(Guid orgId, string name, string email, UserRole role) => new()
    {
        OrganizationId = orgId,
        FullName = name,
        Email = email,
        PasswordHash = [1],
        PasswordSalt = [1],
        PasswordIterations = 210_000,
        Role = role
    };

    private sealed class StaticOptionsMonitor<T>(T currentValue) : IOptionsMonitor<T>
    {
        public T CurrentValue => currentValue;
        public T Get(string? name) => currentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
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

    private sealed class FixedClock(DateTime utcNow) : IDateTimeProvider
    {
        public DateTime UtcNow => utcNow;
        public DateTime UtcNowMicrosecondPrecision => DateTimePrecision.TruncateToMicroseconds(utcNow);
    }
}
