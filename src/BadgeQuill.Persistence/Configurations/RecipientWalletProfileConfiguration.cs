using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class RecipientWalletProfileConfiguration : IEntityTypeConfiguration<RecipientWalletProfile>
{
    public void Configure(EntityTypeBuilder<RecipientWalletProfile> builder)
    {
        builder.ToTable("RecipientWalletProfiles");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Email).IsRequired().HasMaxLength(255);
        builder.Property(x => x.NormalizedEmail).IsRequired().HasMaxLength(255);
        builder.Property(x => x.PublicSlug).IsRequired().HasMaxLength(100);
        builder.Property(x => x.DisplayName).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Headline).HasMaxLength(300);

        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.NormalizedEmail)
            .IsUnique()
            .HasDatabaseName("UX_RecipientWalletProfiles_NormalizedEmail");

        builder.HasIndex(x => x.PublicSlug)
            .IsUnique()
            .HasDatabaseName("UX_RecipientWalletProfiles_PublicSlug");
    }
}
