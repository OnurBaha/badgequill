using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Options;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Persistence.Seeding;

public sealed class DatabaseSeeder
{
    private readonly ApplicationDbContext _dbContext;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IDocumentCryptoService _cryptoService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly BrandOptions _brandOptions;
    private readonly ILogger<DatabaseSeeder> _logger;

    public DatabaseSeeder(
        ApplicationDbContext dbContext,
        IPasswordHasher passwordHasher,
        IDocumentCryptoService cryptoService,
        IDateTimeProvider dateTimeProvider,
        IOptions<BrandOptions> brandOptions,
        ILogger<DatabaseSeeder> logger)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _cryptoService = cryptoService;
        _dateTimeProvider = dateTimeProvider;
        _brandOptions = brandOptions.Value;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var hasOrganizations = await _dbContext.Organizations
            .IgnoreQueryFilters()
            .AnyAsync(cancellationToken);

        if (hasOrganizations)
        {
            _logger.LogInformation("Database already contains seed data; skipping seeding.");
            return;
        }

        var now = _dateTimeProvider.UtcNowMicrosecondPrecision;
        var year = now.Year;
        var prefix = _brandOptions.CodePrefix;

        // 1. Organizations (2 tenants to exercise multi-tenant isolation from Day 1)
        var orgAcademy = new Organization
        {
            Name = "Kalibre Akademi & İSG Merkezi",
            Slug = "kalibre-akademi",
            LegalEntityName = "Kalibre Eğitim ve İş Sağlığı Danışmanlık A.Ş.",
            TaxNumber = "4810058590",
            MersisNumber = "0481005859000014",
            WebsiteDomain = "kalibreakademi.com",
            PrimaryColor = "#0F172A",
            TrustTier = TrustTier.OfficiallyVerified,
            DnsVerificationToken = $"{_brandOptions.DnsTxtPrefix}=ka-9f3c7e1a2b4d",
            DnsVerifiedAtUtc = now.AddDays(-45),
            DomainEmailVerifiedAtUtc = now.AddDays(-44),
            OfficiallyVerifiedAtUtc = now.AddDays(-40),
            RequireApprovalWorkflow = true,
            EnablePublicDirectory = true,
            RenewalReminderDaysJson = "[30,7,1]",
            ActiveSigningKeyId = "org-ka-2026-v1"
        };

        var orgCalibration = new Organization
        {
            Name = "Anadolu Teknik Kalibrasyon",
            Slug = "anadolu-kalibrasyon",
            LegalEntityName = "Anadolu Metroloji ve Kalibrasyon Ltd. Şti.",
            TaxNumber = "3250566851",
            WebsiteDomain = "anadolukalibrasyon.com",
            PrimaryColor = "#1D4ED8",
            TrustTier = TrustTier.DomainVerified,
            DnsVerificationToken = $"{_brandOptions.DnsTxtPrefix}=ak-4d8a1c6f9e20",
            DnsVerifiedAtUtc = now.AddDays(-12),
            DomainEmailVerifiedAtUtc = now.AddDays(-11),
            RequireApprovalWorkflow = false,
            EnablePublicDirectory = false,
            RenewalReminderDaysJson = "[60,30,7]"
        };

        // Generate real Ed25519 keypairs for seeded organizations (encrypted private keys at rest)
        orgAcademy.ActiveSigningKeyId = null;
        _cryptoService.EnsureOrganizationSigningKey(orgAcademy);
        _cryptoService.EnsureOrganizationSigningKey(orgCalibration);

        _dbContext.Organizations.AddRange(orgAcademy, orgCalibration);

        // 2. Users with real PBKDF2-HMAC-SHA512 hashes (210,000 iterations)
        var platformAdmin = CreateUser(null, "Platform Yöneticisi", "admin@kalibreworks.com", "Admin123!Dev", UserRole.PlatformAdmin);
        var academyAdmin = CreateUser(orgAcademy.Id, "Selin Kaya", "orgadmin@kalibreakademi.com", "Demo123!Dev", UserRole.OrgAdmin);
        var academyApprover = CreateUser(orgAcademy.Id, "Dr. Kerem Aydın", "approver@kalibreakademi.com", "Demo123!Dev", UserRole.Approver);
        var academyIssuer = CreateUser(orgAcademy.Id, "Merve Demir", "issuer@kalibreakademi.com", "Demo123!Dev", UserRole.Issuer);
        var calibAdmin = CreateUser(orgCalibration.Id, "Hakan Yılmaz", "admin@anadolukalibrasyon.com", "Demo123!Dev", UserRole.OrgAdmin);

        _dbContext.Users.AddRange(platformAdmin, academyAdmin, academyApprover, academyIssuer, calibAdmin);

        // 3. KYB Verification Requests (1 Approved, 1 PendingReview for SuperAdmin queue)
        var kybApproved = new KybVerificationRequest
        {
            OrganizationId = orgAcademy.Id,
            SubmittedByUserId = academyAdmin.Id,
            LegalEntityName = orgAcademy.LegalEntityName!,
            TaxNumber = orgAcademy.TaxNumber!,
            TaxOffice = "Kadıköy Vergi Dairesi",
            MersisNumber = orgAcademy.MersisNumber,
            TaxCertificateFilePath = "private/kyb/kalibre-akademi/vergi-levhasi.pdf",
            AuthorizationLetterFilePath = "private/kyb/kalibre-akademi/imza-sirkuleri.pdf",
            Status = KybStatus.Approved,
            ReviewedByAdminId = platformAdmin.Id,
            ReviewNote = "VKN checksum, vergi levhası ve alan adı sahipliği doğrulandı.",
            ReviewedAtUtc = now.AddDays(-40)
        };

        var kybPending = new KybVerificationRequest
        {
            OrganizationId = orgCalibration.Id,
            SubmittedByUserId = calibAdmin.Id,
            LegalEntityName = orgCalibration.LegalEntityName!,
            TaxNumber = orgCalibration.TaxNumber!,
            TaxOffice = "Çankaya Vergi Dairesi",
            TaxCertificateFilePath = "private/kyb/anadolu-kalibrasyon/vergi-levhasi.pdf",
            Status = KybStatus.PendingReview
        };

        _dbContext.KybVerificationRequests.AddRange(kybApproved, kybPending);

        // 4. Organization Signers
        var signerAcademyDirector = new OrganizationSigner
        {
            OrganizationId = orgAcademy.Id,
            FullName = "Dr. Kerem Aydın",
            Title = "Eğitim ve İSG Direktörü",
            IsDefault = true
        };

        var signerCalibLead = new OrganizationSigner
        {
            OrganizationId = orgCalibration.Id,
            FullName = "Hakan Yılmaz",
            Title = "Baş Kalibrasyon Mühendisi",
            IsDefault = true
        };

        _dbContext.OrganizationSigners.AddRange(signerAcademyDirector, signerCalibLead);

        // 5. Document Templates + Immutable Template Versions
        var templateCert = new DocumentTemplate
        {
            OrganizationId = orgAcademy.Id,
            Name = "Royal Prestige Başarı Sertifikası",
            Category = DocumentCategory.Certificate,
            Orientation = TemplateOrientation.Landscape,
            BaseStyle = TemplateBaseStyle.ClassicAcademic,
            CurrentVersion = 1,
            IsActive = true
        };

        var templateVip = new DocumentTemplate
        {
            OrganizationId = orgAcademy.Id,
            Name = "Sovereign Obsidian Yönetici Sertifikası",
            Category = DocumentCategory.Certificate,
            Orientation = TemplateOrientation.Landscape,
            BaseStyle = TemplateBaseStyle.ModernMinimal,
            CurrentVersion = 1,
            IsActive = true
        };

        var templateOhs = new DocumentTemplate
        {
            OrganizationId = orgAcademy.Id,
            Name = "6331 Sayılı Kanun İSG Eğitim Belgesi",
            Category = DocumentCategory.HrDocument,
            Orientation = TemplateOrientation.Portrait,
            BaseStyle = TemplateBaseStyle.HrLetterhead,
            CurrentVersion = 1,
            DefaultValidityDays = 365,
            IsActive = true
        };

        var templateDealer = new DocumentTemplate
        {
            OrganizationId = orgAcademy.Id,
            Name = "Yetkili Eğitim / Uygulama Merkezi Belgesi",
            Category = DocumentCategory.Authorization,
            Orientation = TemplateOrientation.Landscape,
            BaseStyle = TemplateBaseStyle.CorporateAuth,
            CurrentVersion = 1,
            DefaultValidityDays = 730,
            IsActive = true
        };

        var templateCalib = new DocumentTemplate
        {
            OrganizationId = orgCalibration.Id,
            Name = "ISO/IEC 17025 Cihaz Kalibrasyon Sertifikası",
            Category = DocumentCategory.WarrantyService,
            Orientation = TemplateOrientation.Portrait,
            BaseStyle = TemplateBaseStyle.ModernMinimal,
            CurrentVersion = 1,
            DefaultValidityDays = 365,
            IsActive = true
        };

        _dbContext.DocumentTemplates.AddRange(templateCert, templateVip, templateOhs, templateDealer, templateCalib);

        var signerAcademySnapshot = """{"fullName":"Dr. Kerem Aydın","title":"Eğitim ve İSG Direktörü","signatureImagePath":null}""";
        var signerCalibSnapshot = """{"fullName":"Hakan Yılmaz","title":"Baş Kalibrasyon Mühendisi","signatureImagePath":null}""";

        var verCert = new DocumentTemplateVersion
        {
            OrganizationId = orgAcademy.Id,
            TemplateId = templateCert.Id,
            VersionNumber = 1,
            Orientation = templateCert.Orientation,
            BaseStyle = templateCert.BaseStyle,
            PrimarySignerId = signerAcademyDirector.Id,
            PrimarySignerSnapshotJson = signerAcademySnapshot,
            LayoutConfigJson = """{"presetTheme":"royal-prestige","accentColor":"#C6A15B","showQr":true,"showFingerprint":true,"bilingual":true,"secondaryTitle":"Advanced .NET 10 & PostgreSQL Architecture"}""",
            SchemaFieldsJson = """[{"key":"courseHours","label":"Eğitim Saati"},{"key":"grade","label":"Başarı Derecesi"}]"""
        };

        var verVip = new DocumentTemplateVersion
        {
            OrganizationId = orgAcademy.Id,
            TemplateId = templateVip.Id,
            VersionNumber = 1,
            Orientation = templateVip.Orientation,
            BaseStyle = templateVip.BaseStyle,
            PrimarySignerId = signerAcademyDirector.Id,
            PrimarySignerSnapshotJson = signerAcademySnapshot,
            LayoutConfigJson = """{"presetTheme":"obsidian-platinum","accentColor":"#E5C77B","showQr":true,"showFingerprint":true}""",
            SchemaFieldsJson = """[{"key":"programCode","label":"Program Kodu"},{"key":"grade","label":"Derece"}]"""
        };

        var verOhs = new DocumentTemplateVersion
        {
            OrganizationId = orgAcademy.Id,
            TemplateId = templateOhs.Id,
            VersionNumber = 1,
            Orientation = templateOhs.Orientation,
            BaseStyle = templateOhs.BaseStyle,
            PrimarySignerId = signerAcademyDirector.Id,
            PrimarySignerSnapshotJson = signerAcademySnapshot,
            LayoutConfigJson = """{"presetTheme":"executive-letterhead","accentColor":"#1E3A5F","showQr":true,"showValidityBanner":true}""",
            SchemaFieldsJson = """[{"key":"hazardClass","label":"Tehlike Sınıfı"},{"key":"department","label":"Departman"}]"""
        };

        var verDealer = new DocumentTemplateVersion
        {
            OrganizationId = orgAcademy.Id,
            TemplateId = templateDealer.Id,
            VersionNumber = 1,
            Orientation = templateDealer.Orientation,
            BaseStyle = templateDealer.BaseStyle,
            PrimarySignerId = signerAcademyDirector.Id,
            PrimarySignerSnapshotJson = signerAcademySnapshot,
            LayoutConfigJson = """{"presetTheme":"official-guilloche","accentColor":"#0E2A47","showQr":true,"showOfficialSeal":true}""",
            SchemaFieldsJson = """[{"key":"dealerCode","label":"Yetkili Kod"},{"key":"region","label":"Bölge"}]"""
        };

        var verCalib = new DocumentTemplateVersion
        {
            OrganizationId = orgCalibration.Id,
            TemplateId = templateCalib.Id,
            VersionNumber = 1,
            Orientation = templateCalib.Orientation,
            BaseStyle = templateCalib.BaseStyle,
            PrimarySignerId = signerCalibLead.Id,
            PrimarySignerSnapshotJson = signerCalibSnapshot,
            LayoutConfigJson = """{"presetTheme":"arctic-calibration","accentColor":"#0C4A6E","showQr":true,"showSerialNumber":true}""",
            SchemaFieldsJson = """[{"key":"serialNumber","label":"Seri Numarası"},{"key":"modelName","label":"Cihaz Modeli"}]"""
        };

        _dbContext.DocumentTemplateVersions.AddRange(verCert, verVip, verOhs, verDealer, verCalib);

        // 6. Issued Documents covering all lifecycle states + renewal chain + multi-tenancy
        var docValidCert = new IssuedDocument
        {
            OrganizationId = orgAcademy.Id,
            TemplateVersionId = verCert.Id,
            CreatedByUserId = academyIssuer.Id,
            ApprovedByUserId = academyApprover.Id,
            DocumentCode = $"{prefix}-{year}-K9X4P2M7",
            Category = DocumentCategory.Certificate,
            Title = "İleri Seviye .NET 10 ve PostgreSQL Mimarisi",
            RecipientName = "Ahmet Emre Çelik",
            RecipientEmail = "ahmet.celik@example.com",
            IssuedAtUtc = now.AddDays(-10),
            Status = DocumentStatus.Issued,
            MetadataJson = """{"courseHours":48,"grade":"Üstün Başarı","programCode":"NET10-PG16"}"""
        };

        var docOldOhs = new IssuedDocument
        {
            OrganizationId = orgAcademy.Id,
            TemplateVersionId = verOhs.Id,
            CreatedByUserId = academyIssuer.Id,
            ApprovedByUserId = academyApprover.Id,
            DocumentCode = $"{prefix}-{year - 1}-H4R8T2V5",
            Category = DocumentCategory.HrDocument,
            Title = "Çok Tehlikeli Sınıf Temel İSG Eğitimi",
            RecipientName = "Zeynep Arslan",
            RecipientEmail = "zeynep.arslan@example.com",
            IssuedAtUtc = now.AddDays(-380),
            ExpiresAtUtc = now.AddDays(-15),
            Status = DocumentStatus.Issued,
            MetadataJson = """{"hazardClass":"Çok Tehlikeli","department":"Üretim","courseHours":16}"""
        };

        var docRenewedOhs = new IssuedDocument
        {
            OrganizationId = orgAcademy.Id,
            TemplateVersionId = verOhs.Id,
            RenewedFromDocumentId = docOldOhs.Id,
            CreatedByUserId = academyIssuer.Id,
            ApprovedByUserId = academyApprover.Id,
            DocumentCode = $"{prefix}-{year}-N7M3Q8W2",
            Category = DocumentCategory.HrDocument,
            Title = "Çok Tehlikeli Sınıf Temel İSG Eğitimi (Yenileme)",
            RecipientName = "Zeynep Arslan",
            RecipientEmail = "zeynep.arslan@example.com",
            IssuedAtUtc = now.AddDays(-2),
            ExpiresAtUtc = now.AddDays(12), // Expiring soon for dashboard alert demo
            Status = DocumentStatus.Issued,
            MetadataJson = """{"hazardClass":"Çok Tehlikeli","department":"Üretim","courseHours":16}"""
        };

        var docPending = new IssuedDocument
        {
            OrganizationId = orgAcademy.Id,
            TemplateVersionId = verCert.Id,
            CreatedByUserId = academyIssuer.Id,
            DocumentCode = $"{prefix}-{year}-P5D2K6J9",
            Category = DocumentCategory.Certificate,
            Title = "React 19 ve TypeScript Mimari Eğitimi",
            RecipientName = "Canan Öztürk",
            RecipientEmail = "canan.ozturk@example.com",
            Status = DocumentStatus.PendingApproval,
            MetadataJson = """{"courseHours":36,"grade":"Başarılı"}"""
        };

        var docRevokedDealer = new IssuedDocument
        {
            OrganizationId = orgAcademy.Id,
            TemplateVersionId = verDealer.Id,
            CreatedByUserId = academyAdmin.Id,
            ApprovedByUserId = academyApprover.Id,
            RevokedByUserId = academyAdmin.Id,
            DocumentCode = $"{prefix}-{year}-R3V9X1C4",
            Category = DocumentCategory.Authorization,
            Title = "Marmara Bölgesi Yetkili Uygulama Merkezi",
            RecipientName = "Kuzey Teknik Hizmetler Ltd. Şti.",
            RecipientEmail = "info@kuzeyteknik.example.com",
            IssuedAtUtc = now.AddDays(-90),
            ExpiresAtUtc = now.AddDays(640),
            Status = DocumentStatus.Revoked,
            RevokedAtUtc = now.AddDays(-3),
            RevocationReason = "Bayilik sözleşmesi 10.12.2026 tarihinde karşılıklı feshedilmiştir.",
            MetadataJson = """{"dealerCode":"MRM-042","region":"İstanbul Anadolu"}"""
        };

        var docActiveDealer = new IssuedDocument
        {
            OrganizationId = orgAcademy.Id,
            TemplateVersionId = verDealer.Id,
            CreatedByUserId = academyAdmin.Id,
            ApprovedByUserId = academyApprover.Id,
            DocumentCode = $"{prefix}-{year}-D4A7M9P3",
            Category = DocumentCategory.Authorization,
            Title = "Ege Bölgesi Yetkili Uygulama & Eğitim Merkezi",
            RecipientName = "Ege Profesyonel Akademi Ltd. Şti.",
            RecipientEmail = "iletisim@egeakademi.example.com",
            IssuedAtUtc = now.AddDays(-20),
            ExpiresAtUtc = now.AddDays(710),
            Status = DocumentStatus.Issued,
            MetadataJson = """{"dealerCode":"EGE-018","region":"İzmir","city":"İzmir"}"""
        };

        var docOrg2Calibration = new IssuedDocument
        {
            OrganizationId = orgCalibration.Id,
            TemplateVersionId = verCalib.Id,
            CreatedByUserId = calibAdmin.Id,
            ApprovedByUserId = calibAdmin.Id,
            DocumentCode = $"{prefix}-{year}-C8L5B2Y6",
            Category = DocumentCategory.WarrantyService,
            Title = "Fluke 87V Dijital Multimetre Kalibrasyon Sertifikası",
            RecipientName = "Ege Savunma Elektronik A.Ş.",
            RecipientEmail = "kalite@egesavunma.example.com",
            IssuedAtUtc = now.AddDays(-5),
            ExpiresAtUtc = now.AddDays(360),
            Status = DocumentStatus.Issued,
            MetadataJson = """{"serialNumber":"FLK-87V-99214","modelName":"Fluke 87V","inspectionScore":"PASS"}"""
        };

        // Sign all issued & revoked demo documents with live canonical SHA-256 + HMAC-SHA256 + Ed25519 + StatusSignature
        _cryptoService.SignIssuedDocument(docValidCert, orgAcademy);
        _cryptoService.SignIssuedDocument(docOldOhs, orgAcademy);
        _cryptoService.SignIssuedDocument(docRenewedOhs, orgAcademy);
        _cryptoService.SignIssuedDocument(docRevokedDealer, orgAcademy);
        _cryptoService.SignIssuedDocument(docActiveDealer, orgAcademy);
        _cryptoService.SignIssuedDocument(docOrg2Calibration, orgCalibration);

        _dbContext.IssuedDocuments.AddRange(
            docValidCert,
            docOldOhs,
            docRenewedOhs,
            docPending,
            docRevokedDealer,
            docActiveDealer,
            docOrg2Calibration);

        // 6b. Sample opt-in public Recipient Wallet Profile (/u/ahmet-celik)
        _dbContext.RecipientWalletProfiles.Add(new RecipientWalletProfile
        {
            Email = "ahmet.celik@example.com",
            DisplayName = "Ahmet Emre Çelik",
            Headline = "Senior .NET & PostgreSQL Architect",
            PublicSlug = "ahmet-celik",
            IsPublicProfileEnabled = true
        });

        // 7. Sample VerificationLogs (human scan, crawler preview, and null-FK NotFound scan)
        _dbContext.VerificationLogs.AddRange(
            new VerificationLog
            {
                IssuedDocumentId = docValidCert.Id,
                OrganizationId = orgAcademy.Id,
                AttemptedCode = docValidCert.DocumentCode,
                VerifiedAtUtc = now.AddHours(-6),
                ResultStatus = VerificationResultStatus.Valid,
                Source = VerificationSource.QrScan,
                IsBotSuspected = false,
                UserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X)"
            },
            new VerificationLog
            {
                IssuedDocumentId = docValidCert.Id,
                OrganizationId = orgAcademy.Id,
                AttemptedCode = docValidCert.DocumentCode,
                VerifiedAtUtc = now.AddHours(-4),
                ResultStatus = VerificationResultStatus.Valid,
                Source = VerificationSource.DirectLink,
                IsBotSuspected = true,
                UserAgent = "LinkedInBot/1.0 (compatible; Mozilla/5.0)"
            },
            new VerificationLog
            {
                IssuedDocumentId = null,
                OrganizationId = null,
                AttemptedCode = $"{prefix}-{year}-INVALID9",
                VerifiedAtUtc = now.AddHours(-1),
                ResultStatus = VerificationResultStatus.NotFound,
                Source = VerificationSource.DirectLink,
                IsBotSuspected = false,
                UserAgent = "Mozilla/5.0"
            });

        // 8. Sample AuditLog
        _dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgAcademy.Id,
            UserId = platformAdmin.Id,
            Action = "KybApproved",
            EntityType = nameof(KybVerificationRequest),
            EntityId = kybApproved.Id.ToString(),
            DetailsJson = """{"note":"Initial seed KYB verification approved"}"""
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded initial demo organizations, users, templates, and documents.");
    }

    private User CreateUser(Guid? organizationId, string fullName, string email, string plainPassword, UserRole role)
    {
        var hashed = _passwordHasher.HashPassword(plainPassword);
        return new User
        {
            OrganizationId = organizationId,
            FullName = fullName,
            Email = email,
            PasswordHash = hashed.Hash,
            PasswordSalt = hashed.Salt,
            PasswordIterations = hashed.Iterations,
            Role = role,
            IsActive = true
        };
    }
}
