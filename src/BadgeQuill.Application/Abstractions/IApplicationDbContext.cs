using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Abstractions;

public interface IApplicationDbContext
{
    DbSet<Organization> Organizations { get; }
    DbSet<User> Users { get; }
    DbSet<KybVerificationRequest> KybVerificationRequests { get; }
    DbSet<OrganizationSigner> OrganizationSigners { get; }
    DbSet<DocumentTemplate> DocumentTemplates { get; }
    DbSet<DocumentTemplateVersion> DocumentTemplateVersions { get; }
    DbSet<IssuanceBatch> IssuanceBatches { get; }
    DbSet<IssuedDocument> IssuedDocuments { get; }
    DbSet<VerificationLog> VerificationLogs { get; }
    DbSet<ApiKey> ApiKeys { get; }
    DbSet<WebhookEndpoint> WebhookEndpoints { get; }
    DbSet<WebhookDelivery> WebhookDeliveries { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<EmailVerificationOtp> EmailVerificationOtps { get; }
    DbSet<RecipientWalletProfile> RecipientWalletProfiles { get; }
    DbSet<RecipientWalletOtp> RecipientWalletOtps { get; }
    DbSet<FraudReport> FraudReports { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
