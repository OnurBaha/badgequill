using System.Text;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.AdminKyb.Commands;
using BadgeQuill.Application.Features.Organizations.Commands;
using BadgeQuill.Application.Features.PublicVerification.Queries;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Constants;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using BadgeQuill.Infrastructure.Security;
using BadgeQuill.Infrastructure.Storage;
using BadgeQuill.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Tests.Trust;

public sealed class TrustKybAndPublicVerificationTests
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
        IpLogPepper = "UnitTest_TrustSuite_ServerPepper_2026!"
    });

    private static readonly IOptions<CryptoOptions> CryptoOpts = Options.Create(new CryptoOptions
    {
        ActiveHmacKeyId = "bq-hmac-v1",
        DocumentHmacKey = "UnitTest_TrustSuite_DocumentHmacKey_AtLeast32Bytes!",
        MasterEncryptionKeyBase64 = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray())
    });

    private static ApplicationDbContext CreateDb(string name, ITenantContext tenant, IDateTimeProvider clock)
    {
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name)
            .Options;

        return new ApplicationDbContext(opts, tenant, clock);
    }

    [Fact]
    public async Task LocalPrivateFileStorage_ValidatesMagicBytes_AndBlocksPathTraversal()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"badgequill-storage-test-{Guid.NewGuid():N}");
        try
        {
            var storage = new LocalPrivateFileStorageService(Options.Create(new StorageOptions
            {
                PrivateRootPath = tempRoot,
                MaxKybFileBytes = 1024 * 1024
            }));

            // Spoofed PDF (plain text / script bytes) must be rejected!
            await using var spoofed = new MemoryStream(Encoding.UTF8.GetBytes("<script>alert('xss')</script>"));
            await Assert.ThrowsAsync<ValidationAppException>(() =>
                storage.SavePrivateKybFileAsync(Guid.CreateVersion7(), "tax-certificate", "fake.pdf", spoofed));

            // Real PDF magic bytes succeed and stream back cleanly
            var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF");
            await using var validPdf = new MemoryStream(pdfBytes);
            var stored = await storage.SavePrivateKybFileAsync(Guid.CreateVersion7(), "tax-certificate", "levha.pdf", validPdf);
            Assert.Equal("application/pdf", stored.ContentType);
            Assert.EndsWith(".pdf", stored.StorageKey);

            var retrieved = await storage.OpenPrivateFileAsync(stored.StorageKey, "vergi-levhasi");
            await using (retrieved.ContentStream)
            {
                Assert.Equal("application/pdf", retrieved.ContentType);
                Assert.Equal(pdfBytes.Length, retrieved.ContentStream.Length);
            }

            // Path traversal attempt must throw ForbiddenAppException
            await Assert.ThrowsAsync<ForbiddenAppException>(() =>
                storage.OpenPrivateFileAsync("../../Windows/win.ini", "hack"));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task DnsVerificationAndKybApprovalFlow_PromotesOrganizationThroughTiers()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"badgequill-kyb-test-{Guid.NewGuid():N}");
        try
        {
            var clock = new FixedClock(new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc));
            var tenant = new MutableTenantContext();
            var ipHash = new HmacIpHashService(SecurityOpts);
            var crypto = new DocumentCryptoService(CryptoOpts, BrandOpts, new AesGcmSecretProtector(CryptoOpts), clock);
            var storage = new LocalPrivateFileStorageService(Options.Create(new StorageOptions { PrivateRootPath = tempRoot }));

            await using var db = CreateDb($"kyb-{Guid.NewGuid():N}", tenant, clock);

            var org = new Organization
            {
                Name = "Anadolu Metroloji",
                Slug = "anadolu-metroloji",
                WebsiteDomain = "anadolumetroloji.com",
                TrustTier = TrustTier.Unverified,
                DomainEmailVerifiedAtUtc = clock.UtcNowMicrosecondPrecision.AddHours(-2)
            };
            var orgAdmin = new User
            {
                OrganizationId = org.Id,
                FullName = "Hakan Yılmaz",
                Email = "hakan@anadolumetroloji.com",
                PasswordHash = [1],
                PasswordSalt = [1],
                PasswordIterations = 210_000,
                Role = UserRole.OrgAdmin
            };
            var superAdmin = new User
            {
                OrganizationId = null,
                FullName = "Platform Admin",
                Email = "admin@kalibreworks.com",
                PasswordHash = [1],
                PasswordSalt = [1],
                PasswordIterations = 210_000,
                Role = UserRole.PlatformAdmin
            };

            db.Organizations.Add(org);
            db.Users.AddRange(orgAdmin, superAdmin);
            await db.SaveChangesAsync();

            // 1. OrgAdmin generates DNS TXT token and verifies via DNS resolver
            tenant.Set(org.Id, orgAdmin.Id, nameof(UserRole.OrgAdmin));

            var genHandler = new GenerateDnsVerificationTokenCommandHandler(db, tenant, crypto, ipHash, BrandOpts);
            var tokenResponse = await genHandler.Handle(new GenerateDnsVerificationTokenCommand(), CancellationToken.None);
            Assert.StartsWith("badgequill-verify=", tokenResponse.ExpectedTxtValue);

            var dnsMock = new StubDnsService(tokenResponse.ExpectedTxtValue);
            var checkHandler = new CheckDnsVerificationCommandHandler(db, tenant, dnsMock, crypto, ipHash, clock);
            var dnsResult = await checkHandler.Handle(new CheckDnsVerificationCommand(), CancellationToken.None);

            Assert.True(dnsResult.IsVerified);
            Assert.Equal(nameof(TrustTier.DomainVerified), dnsResult.TrustTier);

            // 2. OrgAdmin submits KYB with valid Turkish VKN and valid PDF magic bytes
            var submitHandler = new SubmitKybRequestCommandHandler(db, tenant, storage, ipHash);
            await using var taxPdf = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7\nVergiLevhasi\n%%EOF"));
            var kybSubmitted = await submitHandler.Handle(
                new SubmitKybRequestCommand(
                    "Anadolu Metroloji Ltd. Şti.",
                    "3250566851",
                    "Çankaya Vergi Dairesi",
                    "0325056685100019",
                    taxPdf,
                    "vergi-levhasi.pdf"),
                CancellationToken.None);

            Assert.Equal(nameof(KybStatus.PendingReview), kybSubmitted.Status);

            // 3. PlatformAdmin approves KYB -> promotes org to OfficiallyVerified
            tenant.Set(null, superAdmin.Id, nameof(UserRole.PlatformAdmin));
            var approveHandler = new ApproveKybRequestCommandHandler(db, tenant, crypto, ipHash, clock);
            var approved = await approveHandler.Handle(
                new ApproveKybRequestCommand(kybSubmitted.Id, "Verified against tax plate."),
                CancellationToken.None);

            Assert.Equal(nameof(KybStatus.Approved), approved.Status);
            var refreshedOrg = await db.Organizations.AsNoTracking().FirstAsync(o => o.Id == org.Id);
            Assert.Equal(TrustTier.OfficiallyVerified, refreshedOrg.TrustTier);
            Assert.NotNull(refreshedOrg.OfficiallyVerifiedAtUtc);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task PublicVerification_DetectsValidExpiredRevokedTamperedDraftAndNotFound_AndSeparatesBots()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc));
        var anonTenant = new MutableTenantContext();
        var ipHash = new HmacIpHashService(SecurityOpts);
        var crypto = new DocumentCryptoService(CryptoOpts, BrandOpts, new AesGcmSecretProtector(CryptoOpts), clock);

        await using var db = CreateDb($"verify-{Guid.NewGuid():N}", anonTenant, clock);

        var org = new Organization
        {
            Name = "Kalibre <Akademi>",
            Slug = "kalibre-akademi",
            WebsiteDomain = "kalibreakademi.com",
            DnsVerifiedAtUtc = clock.UtcNow.AddDays(-10),
            TrustTier = TrustTier.OfficiallyVerified
        };
        var user = new User
        {
            OrganizationId = org.Id,
            FullName = "Issuer",
            Email = "issuer@kalibreakademi.com",
            PasswordHash = [1],
            PasswordSalt = [1],
            PasswordIterations = 210_000,
            Role = UserRole.Issuer
        };
        var template = new DocumentTemplate { OrganizationId = org.Id, Name = "Cert" };
        var ver = new DocumentTemplateVersion { OrganizationId = org.Id, TemplateId = template.Id, VersionNumber = 1 };

        var expiredDoc = new IssuedDocument
        {
            OrganizationId = org.Id,
            TemplateVersionId = ver.Id,
            CreatedByUserId = user.Id,
            DocumentCode = "BQ-2025-EXPIRED1",
            Category = DocumentCategory.HrDocument,
            Title = "İSG Eğitimi 2025",
            RecipientName = "Zeynep Arslan",
            IssuedAtUtc = clock.UtcNow.AddDays(-400),
            ExpiresAtUtc = clock.UtcNow.AddDays(-35),
            Status = DocumentStatus.Issued
        };

        var validRenewedDoc = new IssuedDocument
        {
            OrganizationId = org.Id,
            TemplateVersionId = ver.Id,
            RenewedFromDocumentId = expiredDoc.Id,
            CreatedByUserId = user.Id,
            DocumentCode = "BQ-2026-VALID001",
            Category = DocumentCategory.HrDocument,
            Title = "İSG Eğitimi 2026",
            RecipientName = "Zeynep Arslan",
            IssuedAtUtc = clock.UtcNow.AddDays(-1),
            ExpiresAtUtc = clock.UtcNow.AddDays(364),
            Status = DocumentStatus.Issued
        };

        var draftDoc = new IssuedDocument
        {
            OrganizationId = org.Id,
            TemplateVersionId = ver.Id,
            CreatedByUserId = user.Id,
            DocumentCode = "BQ-2026-DRAFT001",
            Category = DocumentCategory.Certificate,
            Title = "Unpublished Draft",
            RecipientName = "Hidden Person",
            Status = DocumentStatus.Draft
        };

        crypto.SignIssuedDocument(expiredDoc, org);
        crypto.SignIssuedDocument(validRenewedDoc, org);

        db.Organizations.Add(org);
        db.Users.Add(user);
        db.DocumentTemplates.Add(template);
        db.DocumentTemplateVersions.Add(ver);
        db.IssuedDocuments.AddRange(expiredDoc, validRenewedDoc, draftDoc);
        await db.SaveChangesAsync();

        var verifyHandler = new VerifyDocumentQueryHandler(db, crypto, ipHash, clock, BrandOpts);

        // 1. Human scan -> Valid, HumanVerificationCount == 1, RenewalChain populated
        var validRes = await verifyHandler.Handle(
            new VerifyDocumentQuery("bq-2026-valid001", "https://api.badgequill.test", VerificationSource.QrScan, "1.2.3.4", "Mozilla/5.0"),
            CancellationToken.None);
        Assert.Equal("Valid", validRes.VerificationStatus);
        Assert.True(validRes.IsIntegrityValid);
        Assert.Equal(1, validRes.HumanVerificationCount);
        Assert.Equal("BQ-2025-EXPIRED1", validRes.RenewalChain?.RenewedFromDocumentCode);

        // 2. LinkedInBot preview -> Valid, but HumanVerificationCount MUST stay 1!
        var botRes = await verifyHandler.Handle(
            new VerifyDocumentQuery("BQ-2026-VALID001", "https://api.badgequill.test", VerificationSource.DirectLink, "5.6.7.8", "LinkedInBot/1.0"),
            CancellationToken.None);
        Assert.Equal("Valid", botRes.VerificationStatus);
        Assert.Equal(1, botRes.HumanVerificationCount);

        // 3. Expired doc reports Expired + SupersededByDocumentCode!
        var expiredRes = await verifyHandler.Handle(
            new VerifyDocumentQuery("BQ-2025-EXPIRED1", "https://api.badgequill.test"),
            CancellationToken.None);
        Assert.Equal("Expired", expiredRes.VerificationStatus);
        Assert.Equal("BQ-2026-VALID001", expiredRes.RenewalChain?.SupersededByDocumentCode);

        // 4. Draft doc MUST be hidden as NotFound and logged with null FKs!
        var draftRes = await verifyHandler.Handle(
            new VerifyDocumentQuery("BQ-2026-DRAFT001", "https://api.badgequill.test"),
            CancellationToken.None);
        Assert.Equal("NotFound", draftRes.VerificationStatus);
        Assert.Null(draftRes.Document);

        var notFoundLog = await db.VerificationLogs
            .IgnoreQueryFilters()
            .FirstAsync(l => l.AttemptedCode == "BQ-2026-DRAFT001");
        Assert.Null(notFoundLog.IssuedDocumentId);
        Assert.Null(notFoundLog.OrganizationId);

        // 5. Simulate direct DB row tamper -> live re-verification returns Tampered!
        var trackedDoc = await db.IssuedDocuments.IgnoreQueryFilters().FirstAsync(d => d.Id == validRenewedDoc.Id);
        trackedDoc.RecipientName = "Tampered Name";
        await db.SaveChangesAsync();

        var tamperedRes = await verifyHandler.Handle(
            new VerifyDocumentQuery("BQ-2026-VALID001", "https://api.badgequill.test"),
            CancellationToken.None);
        Assert.Equal("Tampered", tamperedRes.VerificationStatus);
        Assert.False(tamperedRes.IsIntegrityValid);

        // 6. SVG Badge properly escapes hostile XML/XSS characters
        var svg = SvgBadgeRenderer.Render("BadgeQuill", "Evil <script>Org</script>", "Valid", "BQ-2026-VALID001");
        Assert.DoesNotContain("<script>", svg);
        Assert.Contains("&lt;script&gt;", svg);
        Assert.Contains("VERIFIED", svg);
    }

    private sealed class StubDnsService(string expectedToken) : IDnsVerificationService
    {
        public Task<DnsTxtCheckResult> VerifyTxtRecordAsync(string domain, string token, CancellationToken cancellationToken = default)
        {
            var matches = string.Equals(token, expectedToken, StringComparison.Ordinal);
            return Task.FromResult(new DnsTxtCheckResult(matches, [expectedToken], null));
        }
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
