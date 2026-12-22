using System.IO.Compression;
using System.Text;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.Documents.Batches;
using BadgeQuill.Application.Features.Documents.Commands;
using BadgeQuill.Application.Features.Organizations.Signers;
using BadgeQuill.Application.Features.Templates;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Constants;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using BadgeQuill.Infrastructure.Rendering;
using BadgeQuill.Infrastructure.Security;
using BadgeQuill.Infrastructure.Storage;
using BadgeQuill.Infrastructure.Workers;
using BadgeQuill.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Tests.Documents;

public sealed class DocumentWorkflowBatchAndRenewalTests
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
        IpLogPepper = "UnitTest_WorkflowSuite_Pepper_2026!"
    });

    private static readonly IOptions<CryptoOptions> CryptoOpts = Options.Create(new CryptoOptions
    {
        ActiveHmacKeyId = "bq-hmac-v1",
        DocumentHmacKey = "UnitTest_WorkflowSuite_DocumentHmacKey_32Bytes!",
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
    public async Task TemplateVersioning_MakerChecker_Revocation_AndRenewalChain_WorkEndToEnd()
    {
        var clock = new MutableClock(new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc));
        var tenant = new MutableTenantContext();
        var ipHash = new HmacIpHashService(SecurityOpts);
        var crypto = new DocumentCryptoService(CryptoOpts, BrandOpts, new AesGcmSecretProtector(CryptoOpts), clock);
        var codeGen = new BrandDocumentCodeGenerator(BrandOpts, clock);

        await using var db = CreateDb($"workflow-{Guid.NewGuid():N}", tenant, clock);

        var org = new Organization
        {
            Name = "Kalibre Akademi",
            Slug = "kalibre-akademi",
            RequireApprovalWorkflow = true,
            TrustTier = TrustTier.DomainVerified
        };
        var orgAdmin = CreateUser(org.Id, "Admin", "admin@ka.com", UserRole.OrgAdmin);
        var issuer = CreateUser(org.Id, "Issuer", "issuer@ka.com", UserRole.Issuer);
        var approver = CreateUser(org.Id, "Approver", "approver@ka.com", UserRole.Approver);

        db.Organizations.Add(org);
        db.Users.AddRange(orgAdmin, issuer, approver);
        await db.SaveChangesAsync();

        // 1. OrgAdmin creates Signer A & Template v1, then updates to v2 -> v1 remains immutable
        tenant.Set(org.Id, orgAdmin.Id, nameof(UserRole.OrgAdmin));
        var signerHandler = new CreateSignerCommandHandler(db, tenant);
        var signerA = await signerHandler.Handle(new CreateSignerCommand("Dr. Kerem Aydın", "Direktör", true), CancellationToken.None);
        var signerB = await signerHandler.Handle(new CreateSignerCommand("Selin Kaya", "Genel Müdür", false), CancellationToken.None);

        var createTemplateHandler = new CreateTemplateCommandHandler(db, tenant);
        var templateV1 = await createTemplateHandler.Handle(
            new CreateTemplateCommand(
                "İSG Eğitim Belgesi",
                DocumentCategory.HrDocument,
                TemplateOrientation.Portrait,
                TemplateBaseStyle.HrLetterhead,
                DefaultValidityDays: 365,
                PrimarySignerId: signerA.Id,
                SecondarySignerId: null,
                LayoutConfigJson: "{}",
                SchemaFieldsJson: "[]"),
            CancellationToken.None);

        Assert.Equal(1, templateV1.CurrentVersion);
        Assert.Contains("Kerem Aydın", templateV1.LatestVersion.PrimarySignerSnapshotJson!);

        // 2. Issuer submits document while RequireApprovalWorkflow=true -> PendingApproval (unsigned)
        tenant.Set(org.Id, issuer.Id, nameof(UserRole.Issuer));
        var createDocHandler = new CreateDocumentCommandHandler(db, tenant, codeGen, crypto, ipHash, clock, BrandOpts);
        var pendingDoc = await createDocHandler.Handle(
            new CreateDocumentCommand(
                templateV1.Id,
                "Temel İSG Eğitimi",
                "Zeynep Arslan",
                "zeynep@example.com",
                ExpiresAtUtc: null,
                MetadataJson: """{"hazardClass":"Çok Tehlikeli"}"""),
            CancellationToken.None);

        Assert.Equal(nameof(DocumentStatus.PendingApproval), pendingDoc.Status);
        Assert.Null(pendingDoc.PayloadSha256);
        Assert.Equal(templateV1.LatestVersion.Id, pendingDoc.TemplateVersionId);

        // Update template to v2 with Signer B; existing document MUST still point to immutable v1!
        tenant.Set(org.Id, orgAdmin.Id, nameof(UserRole.OrgAdmin));
        var updateTemplateHandler = new UpdateTemplateCommandHandler(db, tenant);
        var templateV2 = await updateTemplateHandler.Handle(
            new UpdateTemplateCommand(
                templateV1.Id,
                "İSG Eğitim Belgesi",
                DocumentCategory.HrDocument,
                TemplateOrientation.Portrait,
                TemplateBaseStyle.HrLetterhead,
                365,
                true,
                signerB.Id,
                null,
                "{}",
                "[]"),
            CancellationToken.None);

        Assert.Equal(2, templateV2.CurrentVersion);
        Assert.NotEqual(templateV1.LatestVersion.Id, templateV2.LatestVersion.Id);

        // 3. Approver approves pending document -> Issued + cryptographically signed
        tenant.Set(org.Id, approver.Id, nameof(UserRole.Approver));
        var approveHandler = new ApproveDocumentCommandHandler(db, tenant, crypto, ipHash, clock, BrandOpts);
        var issuedDoc = await approveHandler.Handle(new ApproveDocumentCommand(pendingDoc.Id), CancellationToken.None);

        Assert.Equal(nameof(DocumentStatus.Issued), issuedDoc.Status);
        Assert.NotNull(issuedDoc.PayloadSha256);
        Assert.Equal(templateV1.LatestVersion.Id, issuedDoc.TemplateVersionId);

        // 4. OrgAdmin renews issued document -> new doc links to source via RenewedFromDocumentId & uses v2!
        tenant.Set(org.Id, orgAdmin.Id, nameof(UserRole.OrgAdmin));
        var renewHandler = new RenewDocumentCommandHandler(db, tenant, codeGen, crypto, ipHash, clock, BrandOpts);
        var renewedDoc = await renewHandler.Handle(
            new RenewDocumentCommand(issuedDoc.Id, clock.UtcNow.AddDays(400)),
            CancellationToken.None);

        Assert.Equal(nameof(DocumentStatus.Issued), renewedDoc.Status);
        Assert.Equal(issuedDoc.Id, renewedDoc.RenewedFromDocumentId);
        Assert.Equal(issuedDoc.DocumentCode, renewedDoc.RenewedFromDocumentCode);
        Assert.Equal(templateV2.LatestVersion.Id, renewedDoc.TemplateVersionId);

        // 5. Revoke original document -> StatusSignature recomputed & passes live integrity check; cannot renew revoked doc!
        var revokeHandler = new RevokeDocumentCommandHandler(db, tenant, crypto, ipHash, clock, BrandOpts);
        var revoked = await revokeHandler.Handle(
            new RevokeDocumentCommand(issuedDoc.Id, "Replaced by annual renewal"),
            CancellationToken.None);

        Assert.Equal(nameof(DocumentStatus.Revoked), revoked.Status);
        var revokedEntity = await db.IssuedDocuments.AsNoTracking().Include(d => d.Organization).FirstAsync(d => d.Id == issuedDoc.Id);
        Assert.True(crypto.VerifyDocumentIntegrity(revokedEntity, revokedEntity.Organization).IsValid);

        await Assert.ThrowsAsync<BusinessRuleAppException>(() =>
            renewHandler.Handle(new RenewDocumentCommand(issuedDoc.Id, clock.UtcNow.AddDays(365)), CancellationToken.None));
    }

    [Fact]
    public async Task CsvBatchProcessor_AndZipDownload_HandlePartialErrors_ExtraMetadata_AndPdfArchive()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"badgequill-batch-test-{Guid.NewGuid():N}");
        try
        {
            var clock = new MutableClock(new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc));
            var tenant = new MutableTenantContext();
            var ipHash = new HmacIpHashService(SecurityOpts);
            var crypto = new DocumentCryptoService(CryptoOpts, BrandOpts, new AesGcmSecretProtector(CryptoOpts), clock);
            var codeGen = new BrandDocumentCodeGenerator(BrandOpts, clock);
            var renderer = new QuestPdfDocumentRenderer();
            var assetStorage = new LocalBrandAssetStorageService(Options.Create(new StorageOptions
            {
                PrivateRootPath = Path.Combine(tempRoot, "private"),
                AssetRootPath = Path.Combine(tempRoot, "assets")
            }));
            var queue = new ChannelBatchJobQueue(Options.Create(new WorkerOptions()));

            await using var db = CreateDb($"batch-{Guid.NewGuid():N}", tenant, clock);

            var org = new Organization { Name = "Kalibre Akademi", Slug = "kalibre-akademi", RequireApprovalWorkflow = false };
            var orgAdmin = CreateUser(org.Id, "Admin", "admin@ka.com", UserRole.OrgAdmin);
            var template = new DocumentTemplate { OrganizationId = org.Id, Name = ".NET Bootcamp", Category = DocumentCategory.Certificate, DefaultValidityDays = 365 };
            var version = new DocumentTemplateVersion { OrganizationId = org.Id, TemplateId = template.Id, VersionNumber = 1, BaseStyle = TemplateBaseStyle.ModernMinimal };

            db.Organizations.Add(org);
            db.Users.Add(orgAdmin);
            db.DocumentTemplates.Add(template);
            db.DocumentTemplateVersions.Add(version);
            await db.SaveChangesAsync();

            tenant.Set(org.Id, orgAdmin.Id, nameof(UserRole.OrgAdmin));

            const string csvContent = """
                RecipientName,RecipientEmail,Title,courseHours,grade
                Ahmet Emre Çelik,ahmet@example.com,.NET 10 Bootcamp,48,A+
                ,missing-name@example.com,.NET 10 Bootcamp,48,B
                Merve Demir,merve@example.com,.NET 10 Bootcamp,48,A
                """;

            await using var csvStream = new MemoryStream(Encoding.UTF8.GetBytes(csvContent));
            var enqueueHandler = new EnqueueCsvBatchCommandHandler(db, tenant, assetStorage, queue, ipHash);
            var queued = await enqueueHandler.Handle(
                new EnqueueCsvBatchCommand(template.Id, "Aralik 2026 Grubu", csvStream, "students.csv"),
                CancellationToken.None);

            Assert.Equal(nameof(BatchStatus.Queued), queued.Status);

            var job = await queue.DequeueAsync(CancellationToken.None);
            var processor = new BatchCsvProcessor(db, assetStorage, codeGen, crypto, clock, NullLogger<BatchCsvProcessor>.Instance);
            await processor.ProcessBatchAsync(job, CancellationToken.None);

            var processedBatch = await db.IssuanceBatches.AsNoTracking().FirstAsync(b => b.Id == queued.Id);
            Assert.Equal(BatchStatus.PartiallyCompleted, processedBatch.Status);
            Assert.Equal(3, processedBatch.TotalCount);
            Assert.Equal(2, processedBatch.SuccessCount);
            Assert.Equal(1, processedBatch.FailedCount);
            Assert.Contains("RecipientName is required", processedBatch.ErrorSummaryJson);

            var batchDocs = await db.IssuedDocuments.AsNoTracking().Where(d => d.BatchId == queued.Id).ToListAsync();
            Assert.Equal(2, batchDocs.Count);
            Assert.All(batchDocs, d =>
            {
                Assert.Equal(DocumentStatus.Issued, d.Status);
                Assert.Contains("\"courseHours\":\"48\"", d.MetadataJson);
                Assert.NotNull(d.Ed25519Signature);
            });

            // Download batch ZIP containing 2 PDFs + summary.csv
            var zipHandler = new DownloadBatchZipQueryHandler(db, assetStorage, renderer, clock, BrandOpts);
            var zipFile = await zipHandler.Handle(new DownloadBatchZipQuery(queued.Id), CancellationToken.None);

            Assert.Equal("application/zip", zipFile.ContentType);
            using var zipMs = new MemoryStream(zipFile.Bytes);
            using var archive = new ZipArchive(zipMs, ZipArchiveMode.Read);
            Assert.Equal(3, archive.Entries.Count); // 2 PDFs + summary.csv
            Assert.Contains(archive.Entries, e => e.Name == "summary.csv");
            Assert.Equal(2, archive.Entries.Count(e => e.Name.EndsWith(".pdf", StringComparison.Ordinal)));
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
    public async Task ExpiryReminderProcessor_DispatchesDeduplicatedRemindersAcrossCadenceStages()
    {
        var clock = new MutableClock(new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc));
        var anon = new MutableTenantContext();
        var emails = new RecordingEmailService();

        await using var db = CreateDb($"expiry-{Guid.NewGuid():N}", anon, clock);

        var org = new Organization
        {
            Name = "Anadolu İSG",
            Slug = "anadolu-isg",
            RenewalReminderDaysJson = "[30,7,1]"
        };
        var user = CreateUser(org.Id, "Admin", "admin@isg.com", UserRole.OrgAdmin);
        var template = new DocumentTemplate { OrganizationId = org.Id, Name = "İSG", Category = DocumentCategory.HrDocument };
        var ver = new DocumentTemplateVersion { OrganizationId = org.Id, TemplateId = template.Id, VersionNumber = 1 };

        var expiringDoc = new IssuedDocument
        {
            OrganizationId = org.Id,
            TemplateVersionId = ver.Id,
            CreatedByUserId = user.Id,
            DocumentCode = "BQ-2026-EXP00001",
            Category = DocumentCategory.HrDocument,
            Title = "Temel İSG Sertifikası",
            RecipientName = "Ali Kaya",
            RecipientEmail = "ali@example.com",
            IssuedAtUtc = clock.UtcNow.AddDays(-345),
            ExpiresAtUtc = clock.UtcNow.AddDays(20), // 20 days remaining -> Stage 1 (<=30d)
            Status = DocumentStatus.Issued
        };

        db.Organizations.Add(org);
        db.Users.Add(user);
        db.DocumentTemplates.Add(template);
        db.DocumentTemplateVersions.Add(ver);
        db.IssuedDocuments.Add(expiringDoc);
        await db.SaveChangesAsync();

        var processor = new ExpiryReminderProcessor(db, emails, clock);

        // Day 0 (20 days left) -> triggers Stage 1
        Assert.Equal(1, await processor.ProcessDueRemindersAsync());
        Assert.Single(emails.Dispatched);

        // Running again on the same day -> 0 duplicate reminders!
        Assert.Equal(0, await processor.ProcessDueRemindersAsync());

        // Advance 15 days (5 days left -> <=7d) -> triggers Stage 2
        clock.AdvanceDays(15);
        Assert.Equal(1, await processor.ProcessDueRemindersAsync());
        Assert.Equal(2, emails.Dispatched.Count);

        // Advance 4 days (1 day left -> <=1d) -> triggers Stage 3
        clock.AdvanceDays(4);
        Assert.Equal(1, await processor.ProcessDueRemindersAsync());
        Assert.Equal(3, emails.Dispatched.Count);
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

    private sealed class MutableClock(DateTime initialUtc) : IDateTimeProvider
    {
        private DateTime _now = initialUtc;
        public DateTime UtcNow => _now;
        public DateTime UtcNowMicrosecondPrecision => DateTimePrecision.TruncateToMicroseconds(_now);
        public void AdvanceDays(int days) => _now = _now.AddDays(days);
    }

    private sealed class RecordingEmailService : IEmailService
    {
        public List<(string Email, string Code, int DaysRemaining)> Dispatched { get; } = [];

        public Task SendCorporateOtpEmailAsync(string toEmail, string organizationName, string otpCode, int expiresInMinutes, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task SendExpiryReminderEmailAsync(
            string toEmail,
            string recipientName,
            string organizationName,
            string documentTitle,
            string documentCode,
            DateTime expiresAtUtc,
            int daysRemaining,
            CancellationToken cancellationToken = default)
        {
            Dispatched.Add((toEmail, documentCode, daysRemaining));
            return Task.CompletedTask;
        }

        public Task SendWalletOtpEmailAsync(
            string toEmail,
            string otpCode,
            int expiresInMinutes,
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
