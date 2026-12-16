using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class EmailVerificationOtpConfiguration : IEntityTypeConfiguration<EmailVerificationOtp>
{
    public void Configure(EntityTypeBuilder<EmailVerificationOtp> builder)
    {
        builder.ToTable("EmailVerificationOtps");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.TargetEmail).IsRequired().HasMaxLength(320);
        builder.Property(x => x.NormalizedTargetEmail).IsRequired().HasMaxLength(320);
        builder.Property(x => x.OtpHash).IsRequired().HasMaxLength(64);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.OrganizationId, x.NormalizedTargetEmail, x.CreatedAtUtc })
            .IsDescending(false, false, true)
            .HasFilter("\"ConsumedAtUtc\" IS NULL AND \"InvalidatedAtUtc\" IS NULL")
            .HasDatabaseName("IX_EmailVerificationOtps_Org_Target_Active");
    }
}
