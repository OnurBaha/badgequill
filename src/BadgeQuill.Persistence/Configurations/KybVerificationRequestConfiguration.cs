using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class KybVerificationRequestConfiguration : IEntityTypeConfiguration<KybVerificationRequest>
{
    public void Configure(EntityTypeBuilder<KybVerificationRequest> builder)
    {
        builder.ToTable("KybVerificationRequests");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.LegalEntityName).IsRequired().HasMaxLength(300);
        builder.Property(x => x.TaxNumber).IsRequired().HasMaxLength(20);
        builder.Property(x => x.TaxOffice).IsRequired().HasMaxLength(150);
        builder.Property(x => x.MersisNumber).HasMaxLength(32);

        builder.Property(x => x.TaxCertificateFilePath).IsRequired().HasMaxLength(500);
        builder.Property(x => x.AuthorizationLetterFilePath).HasMaxLength(500);

        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.ReviewNote).HasMaxLength(1000);

        // PostgreSQL native xmin optimistic concurrency token
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Organization)
            .WithMany(o => o.KybRequests)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SubmittedByUser)
            .WithMany()
            .HasForeignKey(x => x.SubmittedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ReviewedByAdmin)
            .WithMany()
            .HasForeignKey(x => x.ReviewedByAdminId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.Status, x.CreatedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("IX_KybRequests_Status_CreatedAtDesc");

        builder.HasIndex(x => new { x.OrganizationId, x.CreatedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("IX_KybRequests_Org_CreatedAtDesc");
    }
}
