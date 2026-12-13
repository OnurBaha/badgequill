using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class DocumentTemplateConfiguration : IEntityTypeConfiguration<DocumentTemplate>
{
    public void Configure(EntityTypeBuilder<DocumentTemplate> builder)
    {
        builder.ToTable("DocumentTemplates");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        // Alternate key enabling tenant-scoped composite FKs from DocumentTemplateVersions
        builder.HasAlternateKey(x => new { x.OrganizationId, x.Id })
            .HasName("AK_DocumentTemplates_Org_Id");

        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Category).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.Orientation).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.BaseStyle).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.CurrentVersion).HasDefaultValue(1);

        // PostgreSQL native xmin optimistic concurrency token
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Organization)
            .WithMany(o => o.Templates)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.OrganizationId, x.Category, x.IsActive })
            .HasDatabaseName("IX_DocumentTemplates_Org_Category_Active");
    }
}
