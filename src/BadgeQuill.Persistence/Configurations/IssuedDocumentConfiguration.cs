using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class IssuedDocumentConfiguration : IEntityTypeConfiguration<IssuedDocument>
{
    public void Configure(EntityTypeBuilder<IssuedDocument> builder)
    {
        builder.ToTable("IssuedDocuments");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        // Alternate key enabling tenant-scoped self-referencing renewal FK
        builder.HasAlternateKey(x => new { x.OrganizationId, x.Id })
            .HasName("AK_IssuedDocuments_Org_Id");

        builder.Property(x => x.DocumentCode).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Category).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.Title).IsRequired().HasMaxLength(300);
        builder.Property(x => x.RecipientName).IsRequired().HasMaxLength(250);
        builder.Property(x => x.RecipientEmail).HasMaxLength(320);
        builder.Property(x => x.NormalizedRecipientEmail).HasMaxLength(320);

        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.RejectionReason).HasMaxLength(1000);
        builder.Property(x => x.RevocationReason).HasMaxLength(1000);

        builder.Property(x => x.MetadataJson)
            .HasColumnType("jsonb")
            .IsRequired()
            .HasDefaultValueSql("'{}'::jsonb");

        builder.Property(x => x.SigningKeyId).HasMaxLength(64);
        builder.Property(x => x.PayloadSha256).HasMaxLength(64);
        builder.Property(x => x.HmacSignature).HasMaxLength(128);
        builder.Property(x => x.Ed25519Signature).HasMaxLength(128);
        builder.Property(x => x.StatusSignature).HasMaxLength(128);

        // PostgreSQL native xmin optimistic concurrency token
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Organization)
            .WithMany(o => o.IssuedDocuments)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        // Tenant-enforced composite FK to immutable template version
        builder.HasOne(x => x.TemplateVersion)
            .WithMany()
            .HasPrincipalKey(v => new { v.OrganizationId, v.Id })
            .HasForeignKey(d => new { d.OrganizationId, d.TemplateVersionId })
            .OnDelete(DeleteBehavior.Restrict);

        // Tenant-enforced optional composite FK to batch
        builder.HasOne(x => x.Batch)
            .WithMany(b => b.Documents)
            .HasPrincipalKey(b => new { b.OrganizationId, b.Id })
            .HasForeignKey(d => new { d.OrganizationId, d.BatchId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Tenant-enforced optional self-referencing composite FK for renewal chain
        builder.HasOne(x => x.RenewedFromDocument)
            .WithMany(d => d.RenewedDocuments)
            .HasPrincipalKey(d => new { d.OrganizationId, d.Id })
            .HasForeignKey(d => new { d.OrganizationId, d.RenewedFromDocumentId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CreatedByUser)
            .WithMany()
            .HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ApprovedByUser)
            .WithMany()
            .HasForeignKey(x => x.ApprovedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.RevokedByUser)
            .WithMany()
            .HasForeignKey(x => x.RevokedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Global unique lookup index for public /verify/{code}
        builder.HasIndex(x => x.DocumentCode)
            .IsUnique()
            .HasDatabaseName("UX_IssuedDocuments_DocumentCode");

        // Primary tenant dashboard & approval queue index (equality cols first, range/sort last)
        builder.HasIndex(x => new { x.OrganizationId, x.Status, x.CreatedAtUtc })
            .IsDescending(false, false, true)
            .HasDatabaseName("IX_IssuedDocuments_Org_Status_CreatedAtDesc");

        builder.HasIndex(x => new { x.OrganizationId, x.Category, x.CreatedAtUtc })
            .IsDescending(false, false, true)
            .HasDatabaseName("IX_IssuedDocuments_Org_Category_CreatedAtDesc");

        // Compact partial index powering expiring-soon dashboard & daily ExpiryReminderWorker
        builder.HasIndex(x => new { x.OrganizationId, x.ExpiresAtUtc })
            .HasFilter("\"Status\" = 'Issued' AND \"ExpiresAtUtc\" IS NOT NULL")
            .HasDatabaseName("IX_IssuedDocuments_Org_ExpiresAt_Issued");

        // Supports recipient lookup and recipient credential wallet queries
        builder.HasIndex(x => x.NormalizedRecipientEmail)
            .HasFilter("\"NormalizedRecipientEmail\" IS NOT NULL")
            .HasDatabaseName("IX_IssuedDocuments_NormalizedRecipientEmail");

        // Trigram GIN indexes for fast ILIKE '%query%' substring search
        builder.HasIndex(x => x.RecipientName)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops")
            .HasDatabaseName("IX_IssuedDocuments_RecipientName_Trgm");

        builder.HasIndex(x => x.Title)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops")
            .HasDatabaseName("IX_IssuedDocuments_Title_Trgm");
    }
}
