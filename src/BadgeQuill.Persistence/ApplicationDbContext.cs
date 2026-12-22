using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Text;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Common;
using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Persistence;

public sealed class ApplicationDbContext : DbContext, IApplicationDbContext
{
    private readonly ITenantContext _tenantContext;
    private readonly IDateTimeProvider _dateTimeProvider;

    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        ITenantContext tenantContext,
        IDateTimeProvider dateTimeProvider)
        : base(options)
    {
        _tenantContext = tenantContext;
        _dateTimeProvider = dateTimeProvider;
    }

    // Evaluated dynamically per-query by EF Core named query filters (never cached across tenants)
    private bool IsPlatformAdmin => _tenantContext.IsPlatformAdmin;
    private Guid? CurrentOrganizationId => _tenantContext.OrganizationId;

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<User> Users => Set<User>();
    public DbSet<KybVerificationRequest> KybVerificationRequests => Set<KybVerificationRequest>();
    public DbSet<OrganizationSigner> OrganizationSigners => Set<OrganizationSigner>();
    public DbSet<DocumentTemplate> DocumentTemplates => Set<DocumentTemplate>();
    public DbSet<DocumentTemplateVersion> DocumentTemplateVersions => Set<DocumentTemplateVersion>();
    public DbSet<IssuanceBatch> IssuanceBatches => Set<IssuanceBatch>();
    public DbSet<IssuedDocument> IssuedDocuments => Set<IssuedDocument>();
    public DbSet<VerificationLog> VerificationLogs => Set<VerificationLog>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<WebhookEndpoint> WebhookEndpoints => Set<WebhookEndpoint>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<EmailVerificationOtp> EmailVerificationOtps => Set<EmailVerificationOtp>();
    public DbSet<RecipientWalletProfile> RecipientWalletProfiles => Set<RecipientWalletProfile>();
    public DbSet<RecipientWalletOtp> RecipientWalletOtps => Set<RecipientWalletOtp>();
    public DbSet<FraudReport> FraudReports => Set<FraudReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Enable PostgreSQL trigram extension for fast ILIKE '%search%' GIN indexes
        modelBuilder.HasPostgresExtension("pg_trgm");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        ApplyNamedGlobalQueryFilters(modelBuilder);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditAndNormalizationRules();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        ApplyAuditAndNormalizationRules();
        return base.SaveChanges();
    }

    private void ApplyNamedGlobalQueryFilters(ModelBuilder modelBuilder)
    {
        // Soft-delete filters (catalog & config tables only — never on IssuedDocuments or logs)
        modelBuilder.Entity<Organization>()
            .HasQueryFilter(QueryFilterNames.SoftDelete, e => e.DeletedAtUtc == null);

        modelBuilder.Entity<User>()
            .HasQueryFilter(QueryFilterNames.SoftDelete, e => e.DeletedAtUtc == null)
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<OrganizationSigner>()
            .HasQueryFilter(QueryFilterNames.SoftDelete, e => e.DeletedAtUtc == null)
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<DocumentTemplate>()
            .HasQueryFilter(QueryFilterNames.SoftDelete, e => e.DeletedAtUtc == null)
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<ApiKey>()
            .HasQueryFilter(QueryFilterNames.SoftDelete, e => e.DeletedAtUtc == null)
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<WebhookEndpoint>()
            .HasQueryFilter(QueryFilterNames.SoftDelete, e => e.DeletedAtUtc == null)
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        // Fail-closed tenant filters on non-soft-deletable tenant entities
        modelBuilder.Entity<KybVerificationRequest>()
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<DocumentTemplateVersion>()
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<IssuanceBatch>()
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<IssuedDocument>()
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<WebhookDelivery>()
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<VerificationLog>()
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<AuditLog>()
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<EmailVerificationOtp>()
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));

        modelBuilder.Entity<FraudReport>()
            .HasQueryFilter(
                QueryFilterNames.Tenant,
                e => IsPlatformAdmin || (CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId));
    }

    private void ApplyAuditAndNormalizationRules()
    {
        var now = _dateTimeProvider.UtcNowMicrosecondPrecision;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.Id == Guid.Empty)
                {
                    entry.Entity.Id = Guid.CreateVersion7();
                }

                entry.Entity.CreatedAtUtc = entry.Entity.CreatedAtUtc == default
                    ? now
                    : DateTimePrecision.TruncateToMicroseconds(entry.Entity.CreatedAtUtc);
            }
            else if (entry.State == EntityState.Modified && entry.Entity is AuditableEntity auditable)
            {
                auditable.UpdatedAtUtc = now;
            }

            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                NormalizeEntityFields(entry.Entity);
            }
        }
    }

    private static void NormalizeEntityFields(BaseEntity entity)
    {
        switch (entity)
        {
            case User user:
                user.FullName = TextNormalizer.NormalizeUnicode(user.FullName);
                user.Email = TextNormalizer.NormalizeUnicode(user.Email);
                user.NormalizedEmail = TextNormalizer.NormalizeEmail(user.Email);
                break;

            case Organization org:
                org.Name = TextNormalizer.NormalizeUnicode(org.Name);
                org.Slug = TextNormalizer.NormalizeSlug(org.Slug);
                if (!string.IsNullOrWhiteSpace(org.WebsiteDomain))
                {
                    org.WebsiteDomain = TextNormalizer.NormalizeDomain(org.WebsiteDomain);
                }

                break;

            case IssuedDocument doc:
                doc.Title = TextNormalizer.NormalizeUnicode(doc.Title);
                doc.RecipientName = TextNormalizer.NormalizeUnicode(doc.RecipientName);
                if (!string.IsNullOrWhiteSpace(doc.RecipientEmail))
                {
                    doc.RecipientEmail = TextNormalizer.NormalizeUnicode(doc.RecipientEmail);
                    doc.NormalizedRecipientEmail = TextNormalizer.NormalizeEmail(doc.RecipientEmail);
                }
                else
                {
                    doc.NormalizedRecipientEmail = null;
                }

                if (doc.IssuedAtUtc.HasValue)
                {
                    doc.IssuedAtUtc = DateTimePrecision.TruncateToMicroseconds(doc.IssuedAtUtc.Value);
                }

                if (doc.ExpiresAtUtc.HasValue)
                {
                    doc.ExpiresAtUtc = DateTimePrecision.TruncateToMicroseconds(doc.ExpiresAtUtc.Value);
                }

                if (doc.RevokedAtUtc.HasValue)
                {
                    doc.RevokedAtUtc = DateTimePrecision.TruncateToMicroseconds(doc.RevokedAtUtc.Value);
                }

                break;

            case VerificationLog log:
                log.VerifiedAtUtc = DateTimePrecision.TruncateToMicroseconds(log.VerifiedAtUtc);
                break;

            case RefreshToken token:
                token.ExpiresAtUtc = DateTimePrecision.TruncateToMicroseconds(token.ExpiresAtUtc);
                if (token.RevokedAtUtc.HasValue)
                {
                    token.RevokedAtUtc = DateTimePrecision.TruncateToMicroseconds(token.RevokedAtUtc.Value);
                }

                break;

            case EmailVerificationOtp otp:
                otp.TargetEmail = TextNormalizer.NormalizeUnicode(otp.TargetEmail);
                otp.NormalizedTargetEmail = TextNormalizer.NormalizeEmail(otp.TargetEmail);
                otp.ExpiresAtUtc = DateTimePrecision.TruncateToMicroseconds(otp.ExpiresAtUtc);
                if (otp.ConsumedAtUtc.HasValue)
                {
                    otp.ConsumedAtUtc = DateTimePrecision.TruncateToMicroseconds(otp.ConsumedAtUtc.Value);
                }

                if (otp.InvalidatedAtUtc.HasValue)
                {
                    otp.InvalidatedAtUtc = DateTimePrecision.TruncateToMicroseconds(otp.InvalidatedAtUtc.Value);
                }

                break;

            case RecipientWalletProfile profile:
                profile.Email = TextNormalizer.NormalizeUnicode(profile.Email);
                profile.NormalizedEmail = TextNormalizer.NormalizeEmail(profile.Email);
                profile.PublicSlug = TextNormalizer.NormalizeSlug(profile.PublicSlug);
                profile.DisplayName = TextNormalizer.NormalizeUnicode(profile.DisplayName);
                if (!string.IsNullOrWhiteSpace(profile.Headline))
                {
                    profile.Headline = TextNormalizer.NormalizeUnicode(profile.Headline);
                }

                break;

            case RecipientWalletOtp walletOtp:
                walletOtp.Email = TextNormalizer.NormalizeUnicode(walletOtp.Email);
                walletOtp.NormalizedEmail = TextNormalizer.NormalizeEmail(walletOtp.Email);
                walletOtp.ExpiresAtUtc = DateTimePrecision.TruncateToMicroseconds(walletOtp.ExpiresAtUtc);
                if (walletOtp.ConsumedAtUtc.HasValue)
                {
                    walletOtp.ConsumedAtUtc = DateTimePrecision.TruncateToMicroseconds(walletOtp.ConsumedAtUtc.Value);
                }

                if (walletOtp.InvalidatedAtUtc.HasValue)
                {
                    walletOtp.InvalidatedAtUtc = DateTimePrecision.TruncateToMicroseconds(walletOtp.InvalidatedAtUtc.Value);
                }

                break;

            case FraudReport report:
                report.AttemptedCode = report.AttemptedCode.Trim().ToUpperInvariant();
                report.ReasonCategory = TextNormalizer.NormalizeUnicode(report.ReasonCategory);
                report.Details = TextNormalizer.NormalizeUnicode(report.Details);
                if (report.ReviewedAtUtc.HasValue)
                {
                    report.ReviewedAtUtc = DateTimePrecision.TruncateToMicroseconds(report.ReviewedAtUtc.Value);
                }

                break;
        }
    }
}
