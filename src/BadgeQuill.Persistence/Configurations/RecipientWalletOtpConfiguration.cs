using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class RecipientWalletOtpConfiguration : IEntityTypeConfiguration<RecipientWalletOtp>
{
    public void Configure(EntityTypeBuilder<RecipientWalletOtp> builder)
    {
        builder.ToTable("RecipientWalletOtps");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Email).IsRequired().HasMaxLength(255);
        builder.Property(x => x.NormalizedEmail).IsRequired().HasMaxLength(255);
        builder.Property(x => x.OtpHash).IsRequired().HasMaxLength(64);
        builder.Property(x => x.RequestedByIpHmac).HasMaxLength(64);

        builder.HasIndex(x => new { x.NormalizedEmail, x.ExpiresAtUtc })
            .HasFilter("\"ConsumedAtUtc\" IS NULL AND \"InvalidatedAtUtc\" IS NULL")
            .HasDatabaseName("IX_RecipientWalletOtps_ActiveLookup");
    }
}
