using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BadgeQuill.Tests.Persistence;

public sealed class PostgreSqlSchemaModelTests
{
    private static ApplicationDbContext CreateDesignContext(Guid? organizationId = null, bool isPlatformAdmin = false)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=badgequill_test;Username=test;Password=test")
            .Options;

        return new ApplicationDbContext(
            options,
            new StubTenantContext(organizationId, isPlatformAdmin),
            new StubDateTimeProvider());
    }

    private static IModel GetDesignTimeModel(ApplicationDbContext context)
        => context.GetService<IDesignTimeModel>().Model;

    [Fact]
    public void Model_ContainsAll15CoreAndAuthTables_AndEnablesPgTrgmExtension()
    {
        using var context = CreateDesignContext();
        var model = GetDesignTimeModel(context);

        var tableNames = model.GetEntityTypes()
            .Select(e => e.GetTableName())
            .Where(n => n is not null)
            .Distinct()
            .ToHashSet(StringComparer.Ordinal);

        string[] expectedTables =
        [
            "Organizations",
            "Users",
            "KybVerificationRequests",
            "OrganizationSigners",
            "DocumentTemplates",
            "DocumentTemplateVersions",
            "IssuanceBatches",
            "IssuedDocuments",
            "VerificationLogs",
            "ApiKeys",
            "WebhookEndpoints",
            "WebhookDeliveries",
            "AuditLogs",
            "RefreshTokens",
            "EmailVerificationOtps",
            "RecipientWalletProfiles",
            "RecipientWalletOtps",
            "FraudReports"
        ];

        Assert.Equal(expectedTables.Length, tableNames.Count);
        foreach (var table in expectedTables)
        {
            Assert.Contains(table, tableNames);
        }

        var extensions = model.GetPostgresExtensions();
        Assert.Contains(extensions, ext => ext.Name == "pg_trgm");
    }

    [Fact]
    public void Model_EnforcesZeroCascadeDeletes_AndCompositeTenantForeignKeys()
    {
        using var context = CreateDesignContext();
        var model = GetDesignTimeModel(context);
        var allForeignKeys = model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .ToList();

        Assert.NotEmpty(allForeignKeys);
        Assert.All(allForeignKeys, fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));

        AssertCompositeFk(model, typeof(DocumentTemplateVersion), ["OrganizationId", "TemplateId"], typeof(DocumentTemplate));
        AssertCompositeFk(model, typeof(IssuanceBatch), ["OrganizationId", "TemplateVersionId"], typeof(DocumentTemplateVersion));
        AssertCompositeFk(model, typeof(IssuedDocument), ["OrganizationId", "TemplateVersionId"], typeof(DocumentTemplateVersion));
        AssertCompositeFk(model, typeof(IssuedDocument), ["OrganizationId", "BatchId"], typeof(IssuanceBatch));
        AssertCompositeFk(model, typeof(IssuedDocument), ["OrganizationId", "RenewedFromDocumentId"], typeof(IssuedDocument));
        AssertCompositeFk(model, typeof(WebhookDelivery), ["OrganizationId", "WebhookEndpointId"], typeof(WebhookEndpoint));
    }

    [Fact]
    public void Model_ConfiguresNamedQueryFilters_WithoutSoftDeleteOnIssuedDocumentsOrLogs()
    {
        using var context = CreateDesignContext();
        var model = GetDesignTimeModel(context);

        var issuedDocEntity = model.FindEntityType(typeof(IssuedDocument))!;
        var issuedFilters = issuedDocEntity.GetDeclaredQueryFilters().Select(f => f.Key).ToHashSet();
        Assert.Contains(QueryFilterNames.Tenant, issuedFilters);
        Assert.DoesNotContain(QueryFilterNames.SoftDelete, issuedFilters);
        Assert.Null(issuedDocEntity.FindProperty("DeletedAtUtc"));

        var verificationLogEntity = model.FindEntityType(typeof(VerificationLog))!;
        Assert.Null(verificationLogEntity.FindProperty("DeletedAtUtc"));
        Assert.True(verificationLogEntity.FindProperty(nameof(VerificationLog.IssuedDocumentId))!.IsNullable);
        Assert.True(verificationLogEntity.FindProperty(nameof(VerificationLog.OrganizationId))!.IsNullable);

        var userEntity = model.FindEntityType(typeof(User))!;
        var userFilters = userEntity.GetDeclaredQueryFilters().Select(f => f.Key).ToHashSet();
        Assert.Contains(QueryFilterNames.Tenant, userFilters);
        Assert.Contains(QueryFilterNames.SoftDelete, userFilters);
    }

    [Fact]
    public void Model_ConfiguresPostgreSqlXminConcurrency_JsonbColumns_AndCriticalIndexes()
    {
        using var context = CreateDesignContext();
        var model = GetDesignTimeModel(context);

        Type[] concurrentTypes =
        [
            typeof(IssuedDocument),
            typeof(IssuanceBatch),
            typeof(KybVerificationRequest),
            typeof(DocumentTemplate)
        ];

        foreach (var type in concurrentTypes)
        {
            var entity = model.FindEntityType(type)!;
            var rowVersion = entity.FindProperty("RowVersion")!;
            Assert.True(rowVersion.IsConcurrencyToken);
            Assert.Equal("xmin", rowVersion.GetColumnName());
        }

        var docEntity = model.FindEntityType(typeof(IssuedDocument))!;
        Assert.Equal("jsonb", docEntity.FindProperty(nameof(IssuedDocument.MetadataJson))!.GetColumnType());

        var docIndexes = docEntity.GetIndexes().ToDictionary(i => i.GetDatabaseName()!, StringComparer.Ordinal);
        Assert.True(docIndexes["UX_IssuedDocuments_DocumentCode"].IsUnique);
        Assert.Contains("Issued", docIndexes["IX_IssuedDocuments_Org_ExpiresAt_Issued"].GetFilter());
        Assert.Equal("gin", docIndexes["IX_IssuedDocuments_RecipientName_Trgm"].GetMethod());
        Assert.Equal(["gin_trgm_ops"], docIndexes["IX_IssuedDocuments_RecipientName_Trgm"].GetOperators());

        var orgIndexes = model.FindEntityType(typeof(Organization))!
            .GetIndexes()
            .ToDictionary(i => i.GetDatabaseName()!, StringComparer.Ordinal);
        Assert.True(orgIndexes["UX_Organizations_Slug_Active"].IsUnique);
        Assert.True(orgIndexes["UX_Organizations_VerifiedDomain_Active"].IsUnique);

        var webhookDeliveryIndexes = model.FindEntityType(typeof(WebhookDelivery))!
            .GetIndexes()
            .ToDictionary(i => i.GetDatabaseName()!, StringComparer.Ordinal);
        Assert.Contains("Retrying", webhookDeliveryIndexes["IX_WebhookDeliveries_OutboxQueue"].GetFilter());

        var refreshTokenIndexes = model.FindEntityType(typeof(RefreshToken))!
            .GetIndexes()
            .ToDictionary(i => i.GetDatabaseName()!, StringComparer.Ordinal);
        Assert.True(refreshTokenIndexes["UX_RefreshTokens_TokenHash"].IsUnique);
        Assert.Contains("RevokedAtUtc", refreshTokenIndexes["IX_RefreshTokens_User_Active"].GetFilter());

        var otpIndexes = model.FindEntityType(typeof(EmailVerificationOtp))!
            .GetIndexes()
            .ToDictionary(i => i.GetDatabaseName()!, StringComparer.Ordinal);
        Assert.Contains("ConsumedAtUtc", otpIndexes["IX_EmailVerificationOtps_Org_Target_Active"].GetFilter());
    }

    [Fact]
    public void NamedQueryFilters_SelectivelyDisableTenantFilter_WhileKeepingSoftDeleteActive()
    {
        var orgId = Guid.CreateVersion7();
        using var context = CreateDesignContext(organizationId: orgId, isPlatformAdmin: false);

        var filteredSql = context.Users.AsNoTracking().ToQueryString();
        Assert.Contains("\"DeletedAtUtc\" IS NULL", filteredSql);
        Assert.Contains("\"OrganizationId\"", filteredSql);

        var loginLookupSql = context.Users
            .AsNoTracking()
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .ToQueryString();

        Assert.Contains("\"DeletedAtUtc\" IS NULL", loginLookupSql);
        Assert.DoesNotContain(orgId.ToString(), loginLookupSql);
    }

    private static void AssertCompositeFk(
        IModel model,
        Type dependentType,
        string[] fkProperties,
        Type principalType)
    {
        var entity = model.FindEntityType(dependentType)!;
        var hasMatch = entity.GetForeignKeys().Any(fk =>
            fk.PrincipalEntityType.ClrType == principalType &&
            fk.Properties.Select(p => p.Name).SequenceEqual(fkProperties));

        Assert.True(hasMatch, $"Expected composite FK ({string.Join(", ", fkProperties)}) on {dependentType.Name} -> {principalType.Name}");
    }

    private sealed class StubTenantContext(Guid? organizationId, bool isPlatformAdmin) : ITenantContext
    {
        public Guid? OrganizationId => organizationId;
        public Guid? UserId => null;
        public string? Role => isPlatformAdmin ? "PlatformAdmin" : null;
        public bool IsPlatformAdmin => isPlatformAdmin;
        public bool IsAuthenticated => organizationId.HasValue || isPlatformAdmin;
    }

    private sealed class StubDateTimeProvider : IDateTimeProvider
    {
        public DateTime UtcNow => DateTime.UtcNow;
        public DateTime UtcNowMicrosecondPrecision => DateTimePrecision.TruncateToMicroseconds(DateTime.UtcNow);
    }
}
