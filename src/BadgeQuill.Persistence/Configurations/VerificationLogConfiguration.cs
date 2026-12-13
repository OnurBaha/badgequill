using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class VerificationLogConfiguration : IEntityTypeConfiguration<VerificationLog>
{
    public void Configure(EntityTypeBuilder<VerificationLog> builder)
    {
        builder.ToTable("VerificationLogs");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.AttemptedCode).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ResultStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.VerifierIpHmac).HasMaxLength(64);
        builder.Property(x => x.UserAgent).HasMaxLength(512);
        builder.Property(x => x.Source).HasConversion<string>().HasMaxLength(32).IsRequired();

        // Nullable FKs allow recording NotFound scans without violating referential integrity
        builder.HasOne(x => x.IssuedDocument)
            .WithMany(d => d.VerificationLogs)
            .HasForeignKey(x => x.IssuedDocumentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.OrganizationId, x.VerifiedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("IX_VerificationLogs_Org_VerifiedAtDesc");

        builder.HasIndex(x => new { x.IssuedDocumentId, x.VerifiedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("IX_VerificationLogs_Document_VerifiedAtDesc");
    }
}
