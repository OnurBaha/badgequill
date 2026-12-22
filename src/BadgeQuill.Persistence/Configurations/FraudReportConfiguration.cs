using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class FraudReportConfiguration : IEntityTypeConfiguration<FraudReport>
{
    public void Configure(EntityTypeBuilder<FraudReport> builder)
    {
        builder.ToTable("FraudReports");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.AttemptedCode).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ReasonCategory).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Details).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.ReporterEmail).HasMaxLength(255);
        builder.Property(x => x.ReporterIpHmac).HasMaxLength(64);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.ResolutionNote).HasMaxLength(500);

        builder.HasOne<IssuedDocument>()
            .WithMany()
            .HasForeignKey(x => x.IssuedDocumentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Organization>()
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.ReviewedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.OrganizationId, x.Status, x.CreatedAtUtc })
            .IsDescending(false, false, true)
            .HasDatabaseName("IX_FraudReports_Org_Status_Created");

        builder.HasIndex(x => new { x.Status, x.CreatedAtUtc })
            .HasFilter("\"Status\" = 'Open'")
            .HasDatabaseName("IX_FraudReports_Open");
    }
}
