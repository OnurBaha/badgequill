using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.ToTable("Organizations");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Slug).IsRequired().HasMaxLength(100);
        builder.Property(x => x.LegalEntityName).HasMaxLength(300);
        builder.Property(x => x.TaxNumber).HasMaxLength(20);
        builder.Property(x => x.MersisNumber).HasMaxLength(32);
        builder.Property(x => x.WebsiteDomain).HasMaxLength(255);
        builder.Property(x => x.LogoPath).HasMaxLength(500);
        builder.Property(x => x.PrimaryColor).IsRequired().HasMaxLength(16).HasDefaultValue("#0F172A");

        builder.Property(x => x.TrustTier).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.DnsVerificationToken).HasMaxLength(128);

        builder.Property(x => x.RenewalReminderDaysJson)
            .HasColumnType("jsonb")
            .IsRequired()
            .HasDefaultValueSql("'[30,7,1]'::jsonb");

        builder.Property(x => x.ActiveSigningKeyId).HasMaxLength(64);
        builder.Property(x => x.Ed25519PublicKeyPem).HasColumnType("text");
        builder.Property(x => x.Ed25519PrivateKeyEncrypted).HasColumnType("text");

        // Soft-delete-aware partial unique index on Slug
        builder.HasIndex(x => x.Slug)
            .IsUnique()
            .HasFilter("\"DeletedAtUtc\" IS NULL")
            .HasDatabaseName("UX_Organizations_Slug_Active");

        // Only ONE active organization can own a DNS-verified WebsiteDomain
        builder.HasIndex(x => x.WebsiteDomain)
            .IsUnique()
            .HasFilter("\"WebsiteDomain\" IS NOT NULL AND \"DnsVerifiedAtUtc\" IS NOT NULL AND \"DeletedAtUtc\" IS NULL")
            .HasDatabaseName("UX_Organizations_VerifiedDomain_Active");

        builder.HasIndex(x => x.TaxNumber)
            .HasFilter("\"TaxNumber\" IS NOT NULL")
            .HasDatabaseName("IX_Organizations_TaxNumber");
    }
}
