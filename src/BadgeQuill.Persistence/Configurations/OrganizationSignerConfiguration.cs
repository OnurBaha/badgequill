using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class OrganizationSignerConfiguration : IEntityTypeConfiguration<OrganizationSigner>
{
    public void Configure(EntityTypeBuilder<OrganizationSigner> builder)
    {
        builder.ToTable("OrganizationSigners");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        // Alternate key enabling tenant-scoped composite FKs from DocumentTemplateVersions
        builder.HasAlternateKey(x => new { x.OrganizationId, x.Id })
            .HasName("AK_OrganizationSigners_Org_Id");

        builder.Property(x => x.FullName).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
        builder.Property(x => x.SignatureImagePath).HasMaxLength(500);

        builder.HasOne(x => x.Organization)
            .WithMany(o => o.Signers)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.OrganizationId, x.IsDefault })
            .HasDatabaseName("IX_OrganizationSigners_Org_IsDefault");
    }
}
