using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        builder.ToTable("ApiKeys");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Name).IsRequired().HasMaxLength(150);
        builder.Property(x => x.KeyPrefix).IsRequired().HasMaxLength(16);
        builder.Property(x => x.KeyHash).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Scopes).IsRequired().HasMaxLength(256);

        builder.HasOne(x => x.Organization)
            .WithMany(o => o.ApiKeys)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.KeyHash)
            .IsUnique()
            .HasDatabaseName("UX_ApiKeys_KeyHash");

        builder.HasIndex(x => new { x.OrganizationId, x.IsRevoked })
            .HasDatabaseName("IX_ApiKeys_Org_IsRevoked");
    }
}
