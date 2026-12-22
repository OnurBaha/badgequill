using System.Text;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.Directory;
using BadgeQuill.Application.Features.Documents.Historical;
using BadgeQuill.Application.Features.FraudReports;
using BadgeQuill.Application.Features.PublicVerification.Queries;
using BadgeQuill.Application.Features.Wallet;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Constants;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using BadgeQuill.Infrastructure.Rendering;
using BadgeQuill.Infrastructure.Security;
using BadgeQuill.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Tests.Phase2;

public sealed class Phase2EcosystemTests
{
    private static readonly IOptions<BrandOptions> BrandOpts = Options.Create(new BrandOptions
    {
        BrandName = BrandDefaults.BrandName,
        CodePrefix = BrandDefaults.CodePrefix,
        VerifyBaseUrl = "https://verify.badgequill.test/verify",
        DnsTxtPrefix = BrandDefaults.DnsTxtPrefix,
        StudioName = BrandDefaults.StudioName
    });

    private static readonly IOptions<SecurityOptions> SecurityOpts = Options.Create(new SecurityOptions
    {
        IpLogPepper = "Phase2_UnitTest_ServerPepper_2026_Secret!",
        OtpLifetimeMinutes = 10,
        OtpMaxAttempts = 5
    });

    private static readonly IOptions<JwtOptions> JwtOpts = Options.Create(new JwtOptions
    {
        Issuer = "BadgeQuill.Api",
        Audience = "BadgeQuill.Client",
        SigningKey = "Phase2_UnitTest_JwtSigningKey_AtLeast32Bytes!",
        AccessTokenMinutes = 15,
        RefreshTokenDays = 7
    });

    private static readonly IOptions<CryptoOptions> CryptoOpts = Options.Create(new CryptoOptions
    {
        ActiveHmacKeyId = "bq-hmac-v1",
        DocumentHmacKey = "Phase2_UnitTest_DocumentHmacKey_AtLeast32Bytes!",
        MasterEncryptionKeyBase64 = Convert.ToBase64String(Enumerable.Range(10, 32).Select(i => (byte)i).ToArray())
    });

    private static ApplicationDbContext CreateDb(string name, ITenantContext tenant, IDateTimeProvider clock)
    {
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name)
            .Options;

        return new ApplicationDbContext(opts, tenant, clock);
    }

    [Fact]
    public async Task RecipientWallet_OtpAuth_CrossOrgAggregation_AndVisibilityPrivacy_WorkEndToEnd()
    {
        var dbName = $"phase2-wallet-{Guid.NewGuid():N}";
        var now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var clock = new FixedClock(now);
        var ipHash = new HmacIpHashService(SecurityOpts);
        var jwt = new JwtTokenService(JwtOpts, clock);
        var emailSpy = new CapturingEmailService();
        var crypto = new DocumentCryptoService(CryptoOpts, BrandOpts, new AesGcmSecretProtector(CryptoOpts), clock);

        var orgA = new Organization { Name = "Academy A", Slug = "academy-a", TrustTier = TrustTier.OfficiallyVerified };
        var orgB = new Organization { Name = "Institute B", Slug = "institute-b", TrustTier = TrustTier.DomainVerified };
        crypto.EnsureOrganizationSigningKey(orgA);
        crypto.EnsureOrganizationSigningKey(orgB);

        var docA = new IssuedDocument
        {
            OrganizationId = orgA.Id,
            TemplateVersionId = Guid.CreateVersion7(),
            CreatedByUserId = Guid.CreateVersion7(),
            DocumentCode = "BQ-2026-WLT11111",
            Category = DocumentCategory.Certificate,
            Title = "Backend Architecture",
            RecipientName = "Deniz Aksoy",
            RecipientEmail = "deniz.aksoy@example.com",
            IssuedAtUtc = now.AddDays(-5),
            Status = DocumentStatus.Issued,
            IsPublicInWallet = true
        };
        var docB = new IssuedDocument
        {
            OrganizationId = orgB.Id,
            TemplateVersionId = Guid.CreateVersion7(),
            CreatedByUserId = Guid.CreateVersion7(),
            DocumentCode = "BQ-2026-WLT22222",
            Category = DocumentCategory.HrDocument,
            Title = "Annual OHS Safety",
            RecipientName = "Deniz Aksoy",
            RecipientEmail = "DENIZ.AKSOY@EXAMPLE.COM",
            IssuedAtUtc = now.AddDays(-2),
            Status = DocumentStatus.Issued,
            IsPublicInWallet = true
        };
        var otherRecipientDoc = new IssuedDocument
        {
            OrganizationId = orgA.Id,
            TemplateVersionId = Guid.CreateVersion7(),
            CreatedByUserId = Guid.CreateVersion7(),
            DocumentCode = "BQ-2026-WLT99999",
            Category = DocumentCategory.Certificate,
            Title = "Other Person Cert",
            RecipientName = "Someone Else",
            RecipientEmail = "other@example.com",
            IssuedAtUtc = now.AddDays(-1),
            Status = DocumentStatus.Issued,
            IsPublicInWallet = true
        };

        await using (var seedDb = CreateDb(dbName, new TestTenant(null, null, true), clock))
        {
            seedDb.Organizations.AddRange(orgA, orgB);
            seedDb.IssuedDocuments.AddRange(docA, docB, otherRecipientDoc);
            await seedDb.SaveChangesAsync();
        }

        await using var db = CreateDb(dbName, new TestTenant(null, null, false), clock);

        // 1. Request Wallet OTP
        var reqHandler = new RequestWalletOtpCommandHandler(db, ipHash, emailSpy, clock, SecurityOpts);
        var dispatch = await reqHandler.Handle(new RequestWalletOtpCommand("deniz.aksoy@example.com", "1.2.3.4"), CancellationToken.None);
        Assert.NotEmpty(dispatch.MaskedEmail);
        Assert.Equal(6, emailSpy.LastWalletOtp?.Length);

        // 2. Wrong OTP fails
        var verifyHandler = new VerifyWalletOtpCommandHandler(db, ipHash, jwt, clock, SecurityOpts);
        await Assert.ThrowsAsync<BusinessRuleAppException>(() =>
            verifyHandler.Handle(new VerifyWalletOtpCommand("deniz.aksoy@example.com", "000000"), CancellationToken.None));

        // 3. Correct OTP succeeds & issues Wallet JWT
        var auth = await verifyHandler.Handle(
            new VerifyWalletOtpCommand("deniz.aksoy@example.com", emailSpy.LastWalletOtp!),
            CancellationToken.None);
        Assert.NotEmpty(auth.AccessToken);
        Assert.False(auth.Profile.IsPublicProfileEnabled);

        // 4. GetMyWallet aggregates credentials across BOTH Org A and Org B, excluding other recipients
        var myWallet = await new GetMyWalletQueryHandler(db, clock, BrandOpts)
            .Handle(new GetMyWalletQuery(auth.Profile.Email), CancellationToken.None);
        Assert.Equal(2, myWallet.Credentials.Count);

        // 5. Public portfolio is private until opted in
        var portfolioHandler = new GetPublicWalletPortfolioQueryHandler(db, clock, BrandOpts);
        await Assert.ThrowsAsync<NotFoundAppException>(() =>
            portfolioHandler.Handle(new GetPublicWalletPortfolioQuery(auth.Profile.PublicSlug), CancellationToken.None));

        // 6. Hide docB, attempt to modify another user's doc (blocked!), and opt in public portfolio
        var toggleHandler = new ToggleWalletDocumentVisibilityCommandHandler(db, clock, BrandOpts);
        await toggleHandler.Handle(
            new ToggleWalletDocumentVisibilityCommand(auth.Profile.Email, docB.Id, false),
            CancellationToken.None);

        await Assert.ThrowsAsync<NotFoundAppException>(() =>
            toggleHandler.Handle(
                new ToggleWalletDocumentVisibilityCommand(auth.Profile.Email, otherRecipientDoc.Id, false),
                CancellationToken.None));

        await new UpdateWalletProfileCommandHandler(db).Handle(
            new UpdateWalletProfileCommand(auth.Profile.Email, "Deniz Aksoy", "Cloud Engineer", "deniz-aksoy", true),
            CancellationToken.None);

        var publicPortfolio = await portfolioHandler.Handle(
            new GetPublicWalletPortfolioQuery("deniz-aksoy"),
            CancellationToken.None);

        Assert.Equal("Deniz Aksoy", publicPortfolio.DisplayName);
        Assert.Single(publicPortfolio.Credentials);
        Assert.Equal("BQ-2026-WLT11111", publicPortfolio.Credentials[0].DocumentCode);
    }

    [Fact]
    public async Task PublicDirectory_ShowsOnlyActiveNonExpiredAuthorizations_AndRespectsOptInFlag()
    {
        var dbName = $"phase2-dir-{Guid.NewGuid():N}";
        var now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var clock = new FixedClock(now);

        var orgEnabled = new Organization
        {
            Name = "Brand Motors",
            Slug = "brand-motors",
            EnablePublicDirectory = true,
            TrustTier = TrustTier.OfficiallyVerified
        };
        var orgDisabled = new Organization
        {
            Name = "Private Corp",
            Slug = "private-corp",
            EnablePublicDirectory = false
        };

        await using (var seedDb = CreateDb(dbName, new TestTenant(null, null, true), clock))
        {
            seedDb.Organizations.AddRange(orgEnabled, orgDisabled);
            seedDb.IssuedDocuments.AddRange(
                new IssuedDocument
                {
                    OrganizationId = orgEnabled.Id,
                    TemplateVersionId = Guid.CreateVersion7(),
                    CreatedByUserId = Guid.CreateVersion7(),
                    DocumentCode = "BQ-2026-DIR00001",
                    Category = DocumentCategory.Authorization,
                    Title = "Authorized Service",
                    RecipientName = "Izmir Teknik Servis",
                    IssuedAtUtc = now.AddDays(-10),
                    ExpiresAtUtc = now.AddDays(300),
                    Status = DocumentStatus.Issued,
                    MetadataJson = """{"city":"Izmir","dealerCode":"IZM-01"}"""
                },
                new IssuedDocument
                {
                    OrganizationId = orgEnabled.Id,
                    TemplateVersionId = Guid.CreateVersion7(),
                    CreatedByUserId = Guid.CreateVersion7(),
                    DocumentCode = "BQ-2026-DIR00002",
                    Category = DocumentCategory.Authorization,
                    Title = "Expired Service",
                    RecipientName = "Old Dealer",
                    IssuedAtUtc = now.AddDays(-400),
                    ExpiresAtUtc = now.AddDays(-10),
                    Status = DocumentStatus.Issued
                },
                new IssuedDocument
                {
                    OrganizationId = orgEnabled.Id,
                    TemplateVersionId = Guid.CreateVersion7(),
                    CreatedByUserId = Guid.CreateVersion7(),
                    DocumentCode = "BQ-2026-DIR00003",
                    Category = DocumentCategory.Authorization,
                    Title = "Revoked Service",
                    RecipientName = "Revoked Dealer",
                    IssuedAtUtc = now.AddDays(-30),
                    Status = DocumentStatus.Revoked
                },
                new IssuedDocument
                {
                    OrganizationId = orgEnabled.Id,
                    TemplateVersionId = Guid.CreateVersion7(),
                    CreatedByUserId = Guid.CreateVersion7(),
                    DocumentCode = "BQ-2026-DIR00004",
                    Category = DocumentCategory.Certificate,
                    Title = "Training Cert",
                    RecipientName = "Not A Dealer",
                    IssuedAtUtc = now.AddDays(-5),
                    Status = DocumentStatus.Issued
                });
            await seedDb.SaveChangesAsync();
        }

        await using var db = CreateDb(dbName, new TestTenant(null, null, false), clock);
        var handler = new GetPublicOrganizationDirectoryQueryHandler(db, clock, BrandOpts);

        var result = await handler.Handle(new GetPublicOrganizationDirectoryQuery("brand-motors", "IZM-01"), CancellationToken.None);
        Assert.Equal("Brand Motors", result.Organization.Name);
        Assert.Single(result.Entries.Items);
        Assert.Equal("BQ-2026-DIR00001", result.Entries.Items[0].DocumentCode);

        await Assert.ThrowsAsync<NotFoundAppException>(() =>
            handler.Handle(new GetPublicOrganizationDirectoryQuery("private-corp"), CancellationToken.None));
    }

    [Fact]
    public async Task BulkVerify_DetectsValidExpiredRevokedTamperedAndNotFoundInOneBatch()
    {
        var dbName = $"phase2-bulk-{Guid.NewGuid():N}";
        var now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var clock = new FixedClock(now);
        var crypto = new DocumentCryptoService(CryptoOpts, BrandOpts, new AesGcmSecretProtector(CryptoOpts), clock);

        var org = new Organization { Name = "Bulk Org", Slug = "bulk-org", TrustTier = TrustTier.DomainVerified };
        crypto.EnsureOrganizationSigningKey(org);

        var validDoc = new IssuedDocument
        {
            OrganizationId = org.Id,
            TemplateVersionId = Guid.CreateVersion7(),
            CreatedByUserId = Guid.CreateVersion7(),
            DocumentCode = "BQ-2026-BLKVALID",
            Category = DocumentCategory.Certificate,
            Title = "Valid Cert",
            RecipientName = "Alice",
            IssuedAtUtc = now.AddDays(-5),
            Status = DocumentStatus.Issued
        };
        var expiredDoc = new IssuedDocument
        {
            OrganizationId = org.Id,
            TemplateVersionId = Guid.CreateVersion7(),
            CreatedByUserId = Guid.CreateVersion7(),
            DocumentCode = "BQ-2025-BLKEXPIR",
            Category = DocumentCategory.HrDocument,
            Title = "Expired Cert",
            RecipientName = "Bob",
            IssuedAtUtc = now.AddDays(-400),
            ExpiresAtUtc = now.AddDays(-5),
            Status = DocumentStatus.Issued
        };
        var revokedDoc = new IssuedDocument
        {
            OrganizationId = org.Id,
            TemplateVersionId = Guid.CreateVersion7(),
            CreatedByUserId = Guid.CreateVersion7(),
            DocumentCode = "BQ-2026-BLKREVOK",
            Category = DocumentCategory.Authorization,
            Title = "Revoked Auth",
            RecipientName = "Charlie",
            IssuedAtUtc = now.AddDays(-20),
            RevokedAtUtc = now.AddDays(-2),
            RevocationReason = "Cancelled",
            Status = DocumentStatus.Revoked
        };
        var tamperedDoc = new IssuedDocument
        {
            OrganizationId = org.Id,
            TemplateVersionId = Guid.CreateVersion7(),
            CreatedByUserId = Guid.CreateVersion7(),
            DocumentCode = "BQ-2026-BLKTAMPR",
            Category = DocumentCategory.Certificate,
            Title = "Original Title",
            RecipientName = "Dave",
            IssuedAtUtc = now.AddDays(-10),
            Status = DocumentStatus.Issued
        };

        crypto.SignIssuedDocument(validDoc, org);
        crypto.SignIssuedDocument(expiredDoc, org);
        crypto.SignIssuedDocument(revokedDoc, org);
        crypto.SignIssuedDocument(tamperedDoc, org);

        // Simulate rogue SQL tampering after signing
        tamperedDoc.RecipientName = "Forged Name";

        await using (var seedDb = CreateDb(dbName, new TestTenant(null, null, true), clock))
        {
            seedDb.Organizations.Add(org);
            seedDb.IssuedDocuments.AddRange(validDoc, expiredDoc, revokedDoc, tamperedDoc);
            await seedDb.SaveChangesAsync();
        }

        await using var db = CreateDb(dbName, new TestTenant(null, null, false), clock);
        var handler = new BulkVerifyDocumentsQueryHandler(db, crypto, clock, BrandOpts);

        var response = await handler.Handle(
            new BulkVerifyDocumentsQuery([
                "bq-2026-blkvalid",
                "BQ-2025-BLKEXPIR",
                "BQ-2026-BLKREVOK",
                "BQ-2026-BLKTAMPR",
                "BQ-2026-MISSING9"
            ]),
            CancellationToken.None);

        Assert.Equal(5, response.TotalRequested);
        Assert.Equal(1, response.ValidCount);
        Assert.Equal(1, response.ExpiredCount);
        Assert.Equal(1, response.RevokedCount);
        Assert.Equal(1, response.TamperedCount);
        Assert.Equal(1, response.NotFoundCount);

        var validator = new BulkVerifyDocumentsQueryValidator();
        var tooMany = Enumerable.Range(1, 501).Select(i => $"BQ-2026-{i:D8}").ToList();
        Assert.False(validator.Validate(new BulkVerifyDocumentsQuery(tooMany)).IsValid);
    }

    [Fact]
    public async Task FraudReports_IsolateByTenant_AndSecurityAlertsDetectCodeGuessingBursts()
    {
        var dbName = $"phase2-fraud-{Guid.NewGuid():N}";
        var now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var clock = new FixedClock(now);
        var ipHash = new HmacIpHashService(SecurityOpts);

        var orgA = new Organization { Name = "Org A", Slug = "org-a" };
        var orgB = new Organization { Name = "Org B", Slug = "org-b" };
        var docA = new IssuedDocument
        {
            OrganizationId = orgA.Id,
            TemplateVersionId = Guid.CreateVersion7(),
            CreatedByUserId = Guid.CreateVersion7(),
            DocumentCode = "BQ-2026-FRD12345",
            Category = DocumentCategory.Certificate,
            Title = "Cert A",
            RecipientName = "Recipient A",
            IssuedAtUtc = now.AddDays(-2),
            Status = DocumentStatus.Issued
        };

        await using (var seedDb = CreateDb(dbName, new TestTenant(null, null, true), clock))
        {
            seedDb.Organizations.AddRange(orgA, orgB);
            seedDb.IssuedDocuments.Add(docA);

            var attackerIp = ipHash.HashIpAddress("203.0.113.55");
            for (var i = 0; i < 12; i++)
            {
                seedDb.VerificationLogs.Add(new VerificationLog
                {
                    AttemptedCode = $"BQ-2026-GUESS{i:D3}",
                    VerifiedAtUtc = now.AddMinutes(-i),
                    ResultStatus = VerificationResultStatus.NotFound,
                    VerifierIpHmac = attackerIp,
                    Source = VerificationSource.DirectLink
                });
            }

            await seedDb.SaveChangesAsync();
        }

        // Anonymous verifier reports docA
        await using (var anonDb = CreateDb(dbName, new TestTenant(null, null, false), clock))
        {
            var submitted = await new SubmitFraudReportCommandHandler(anonDb, ipHash).Handle(
                new SubmitFraudReportCommand("BQ-2026-FRD12345", "SuspectedForgery", "Printed PDF has altered recipient name.", "hr@company.com", "198.51.100.10"),
                CancellationToken.None);

            Assert.Equal(orgA.Id, submitted.OrganizationId);
            Assert.Equal(docA.Id, submitted.IssuedDocumentId);
        }

        // Org B sees zero fraud reports (strict multi-tenant isolation)
        await using (var orgBDb = CreateDb(dbName, new TestTenant(orgB.Id, Guid.CreateVersion7(), false), clock))
        {
            var orgBReports = await new GetFraudReportsQueryHandler(orgBDb)
                .Handle(new GetFraudReportsQuery(), CancellationToken.None);
            Assert.Empty(orgBReports);
        }

        // Org A sees its open fraud report AND the 12-probe code-guessing burst alert
        await using (var orgADb = CreateDb(dbName, new TestTenant(orgA.Id, Guid.CreateVersion7(), false), clock))
        {
            var alerts = await new GetSecurityAlertsQueryHandler(orgADb, clock)
                .Handle(new GetSecurityAlertsQuery(), CancellationToken.None);

            Assert.Equal(1, alerts.OpenFraudReportsCount);
            Assert.Equal(12, alerts.NotFoundAttemptsLast24Hours);
            Assert.Equal(1, alerts.SuspiciousIpBurstsLast24Hours);
            Assert.True(alerts.HasActiveAnomalyAlert);
        }
    }

    [Fact]
    public async Task HistoricalImporter_PreservesPastIssueDateWithValidCryptoSignature_AndBilingualRendererProducesPdf()
    {
        var dbName = $"phase2-hist-{Guid.NewGuid():N}";
        var now = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var clock = new FixedClock(now);
        var ipHash = new HmacIpHashService(SecurityOpts);
        var crypto = new DocumentCryptoService(CryptoOpts, BrandOpts, new AesGcmSecretProtector(CryptoOpts), clock);
        var codeGen = new BrandDocumentCodeGenerator(BrandOpts, clock);

        var org = new Organization { Name = "Archive Academy", Slug = "archive-academy" };
        crypto.EnsureOrganizationSigningKey(org);
        var adminId = Guid.CreateVersion7();

        var template = new DocumentTemplate
        {
            OrganizationId = org.Id,
            Name = "Legacy Diploma",
            Category = DocumentCategory.Certificate,
            Orientation = TemplateOrientation.Landscape,
            BaseStyle = TemplateBaseStyle.ModernMinimal,
            CurrentVersion = 1,
            IsActive = true
        };
        var version = new DocumentTemplateVersion
        {
            OrganizationId = org.Id,
            TemplateId = template.Id,
            VersionNumber = 1,
            Orientation = TemplateOrientation.Landscape,
            BaseStyle = TemplateBaseStyle.ModernMinimal,
            LayoutConfigJson = """{"accentColor":"#0F172A","bilingual":true,"secondaryTitle":"Software Engineering Diploma"}""",
            SchemaFieldsJson = "[]"
        };

        await using (var seedDb = CreateDb(dbName, new TestTenant(org.Id, adminId, false), clock))
        {
            seedDb.Organizations.Add(org);
            seedDb.DocumentTemplates.Add(template);
            seedDb.DocumentTemplateVersions.Add(version);
            await seedDb.SaveChangesAsync();
        }

        await using var db = CreateDb(dbName, new TestTenant(org.Id, adminId, false), clock);
        var importHandler = new ImportHistoricalDocumentCommandHandler(
            db, new TestTenant(org.Id, adminId, false), codeGen, crypto, ipHash, clock, BrandOpts);

        var historicalDate = new DateTime(2022, 6, 15, 10, 30, 0, DateTimeKind.Utc);
        var imported = await importHandler.Handle(
            new ImportHistoricalDocumentCommand(
                template.Id,
                "Yazılım Mühendisliği Sertifikası",
                "Ece Yıldız",
                "ece@example.com",
                historicalDate,
                null,
                "LEGACY-2022-041",
                null),
            CancellationToken.None);

        Assert.Equal(historicalDate, imported.IssuedAtUtc);
        Assert.Contains("LEGACY-2022-041", imported.MetadataJson);
        Assert.StartsWith("BQ-2022-", imported.DocumentCode);

        // Live cryptographic verification passes for the historical credential
        var persisted = await db.IssuedDocuments.FirstAsync(d => d.Id == imported.Id);
        var verify = crypto.VerifyDocumentIntegrity(persisted, org);
        Assert.True(verify.IsValid);

        // Rejects future dates
        await Assert.ThrowsAsync<ValidationAppException>(() =>
            importHandler.Handle(
                new ImportHistoricalDocumentCommand(
                    template.Id, "Future", "Test", null, now.AddDays(5), null, null, null),
                CancellationToken.None));

        // CSV historical importer handles valid + invalid rows independently
        var csvBody = "RecipientName,RecipientEmail,Title,IssuedAtUtc,LegacyCode\n"
                    + "Mert Can,mert@example.com,Legacy OHS,2023-03-10,OHS-99\n"
                    + ",bad@example.com,Missing Name,2023-03-10,BAD-1\n";
        await using var csvStream = new MemoryStream(Encoding.UTF8.GetBytes(csvBody));
        var csvHandler = new ImportHistoricalCsvCommandHandler(
            db, new TestTenant(org.Id, adminId, false), codeGen, crypto, ipHash, clock);

        var csvResult = await csvHandler.Handle(
            new ImportHistoricalCsvCommand(template.Id, csvStream, "archive.csv"),
            CancellationToken.None);
        Assert.Equal(2, csvResult.TotalRows);
        Assert.Equal(1, csvResult.ImportedCount);
        Assert.Equal(1, csvResult.FailedCount);

        // Bilingual QuestPDF rendering produces valid PDF bytes
        var renderer = new QuestPdfDocumentRenderer();
        var pdfBytes = renderer.RenderPdf(new DocumentRenderModel(
            DocumentCode: imported.DocumentCode,
            Title: imported.Title,
            Category: DocumentCategory.Certificate,
            RecipientName: imported.RecipientName,
            IssuedAtUtc: historicalDate,
            ExpiresAtUtc: null,
            VerifyUrl: imported.VerifyUrl,
            PayloadSha256: imported.PayloadSha256,
            MetadataJson: imported.MetadataJson,
            BrandName: BrandDefaults.BrandName,
            OrganizationName: org.Name,
            OrganizationLegalName: org.Name,
            VerifiedDomain: "archive.example.com",
            OrganizationPrimaryColor: "#0F172A",
            OrganizationTrustTier: TrustTier.DomainVerified,
            OrganizationLogoBytes: null,
            Orientation: TemplateOrientation.Landscape,
            BaseStyle: TemplateBaseStyle.ModernMinimal,
            LayoutConfigJson: version.LayoutConfigJson,
            BackgroundImageBytes: null,
            PrimarySigner: null,
            SecondarySigner: null,
            WatermarkText: null));

        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
    }

    private sealed class FixedClock(DateTime utcNow) : IDateTimeProvider
    {
        public DateTime UtcNow => utcNow;
        public DateTime UtcNowMicrosecondPrecision => DateTimePrecision.TruncateToMicroseconds(utcNow);
    }

    private sealed class TestTenant(Guid? orgId, Guid? userId, bool isPlatformAdmin) : ITenantContext
    {
        public Guid? OrganizationId => orgId;
        public Guid? UserId => userId;
        public string? Role => isPlatformAdmin ? nameof(UserRole.PlatformAdmin) : (orgId.HasValue ? nameof(UserRole.OrgAdmin) : null);
        public bool IsPlatformAdmin => isPlatformAdmin;
        public bool IsAuthenticated => userId.HasValue || isPlatformAdmin;
    }

    private sealed class CapturingEmailService : IEmailService
    {
        public string? LastWalletOtp { get; private set; }

        public Task SendCorporateOtpEmailAsync(string toEmail, string organizationName, string otpCode, int expiresInMinutes, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SendExpiryReminderEmailAsync(string toEmail, string recipientName, string organizationName, string documentTitle, string documentCode, DateTime expiresAtUtc, int daysRemaining, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SendWalletOtpEmailAsync(string toEmail, string otpCode, int expiresInMinutes, CancellationToken cancellationToken = default)
        {
            LastWalletOtp = otpCode;
            return Task.CompletedTask;
        }
    }
}
