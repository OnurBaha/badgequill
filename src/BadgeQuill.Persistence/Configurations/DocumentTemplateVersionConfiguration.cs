using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class DocumentTemplateVersionConfiguration : IEntityTypeConfiguration<DocumentTemplateVersion>
{
    public void Configure(EntityTypeBuilder<DocumentTemplateVersion> builder)
    {
        builder.ToTable("DocumentTemplateVersions");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        // Alternate key enabling tenant-scoped composite FKs from IssuanceBatches & IssuedDocuments
        builder.HasAlternateKey(x => new { x.OrganizationId, x.Id })
            .HasName("AK_DocumentTemplateVersions_Org_Id");

        builder.Property(x => x.VersionNumber).IsRequired();
        builder.Property(x => x.Orientation).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.BaseStyle).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.BackgroundImagePath).HasMaxLength(500);

        builder.Property(x => x.PrimarySignerSnapshotJson).HasColumnType("jsonb");
        builder.Property(x => x.SecondarySignerSnapshotJson).HasColumnType("jsonb");
        builder.Property(x => x.LayoutConfigJson).HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'{}'::jsonb");
        builder.Property(x => x.SchemaFieldsJson).HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb");

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        // Tenant-enforced composite FK: a template version MUST belong to the same org as its template
        builder.HasOne(x => x.Template)
            .WithMany(t => t.Versions)
            .HasPrincipalKey(t => new { t.OrganizationId, t.Id })
            .HasForeignKey(v => new { v.OrganizationId, v.TemplateId })
            .OnDelete(DeleteBehavior.Restrict);

        // Tenant-enforced optional composite FKs for signers
        builder.HasOne(x => x.PrimarySigner)
            .WithMany()
            .HasPrincipalKey(s => new { s.OrganizationId, s.Id })
            .HasForeignKey(v => new { v.OrganizationId, v.PrimarySignerId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.SecondarySigner)
            .WithMany()
            .HasPrincipalKey(s => new { s.OrganizationId, s.Id })
            .HasForeignKey(v => new { v.OrganizationId, v.SecondarySignerId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TemplateId, x.VersionNumber })
            .IsUnique()
            .HasDatabaseName("UX_DocumentTemplateVersions_Template_Version");
    }
}
