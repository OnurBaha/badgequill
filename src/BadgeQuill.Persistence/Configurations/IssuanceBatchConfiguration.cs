using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class IssuanceBatchConfiguration : IEntityTypeConfiguration<IssuanceBatch>
{
    public void Configure(EntityTypeBuilder<IssuanceBatch> builder)
    {
        builder.ToTable("IssuanceBatches");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        // Alternate key enabling tenant-scoped optional composite FK from IssuedDocuments
        builder.HasAlternateKey(x => new { x.OrganizationId, x.Id })
            .HasName("AK_IssuanceBatches_Org_Id");

        builder.Property(x => x.BatchName).IsRequired().HasMaxLength(250);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.ErrorSummaryJson).HasColumnType("jsonb");

        // PostgreSQL native xmin optimistic concurrency token
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.TemplateVersion)
            .WithMany()
            .HasPrincipalKey(v => new { v.OrganizationId, v.Id })
            .HasForeignKey(b => new { b.OrganizationId, b.TemplateVersionId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CreatedByUser)
            .WithMany()
            .HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.OrganizationId, x.CreatedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("IX_IssuanceBatches_Org_CreatedAtDesc");

        builder.HasIndex(x => new { x.Status, x.CreatedAtUtc })
            .HasFilter("\"Status\" IN ('Queued', 'Processing')")
            .HasDatabaseName("IX_IssuanceBatches_ActiveQueue");
    }
}
