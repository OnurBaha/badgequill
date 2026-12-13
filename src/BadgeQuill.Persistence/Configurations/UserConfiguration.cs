using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.FullName).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Email).IsRequired().HasMaxLength(320);
        builder.Property(x => x.NormalizedEmail).IsRequired().HasMaxLength(320);

        builder.Property(x => x.PasswordHash).IsRequired().HasColumnType("bytea");
        builder.Property(x => x.PasswordSalt).IsRequired().HasColumnType("bytea");
        builder.Property(x => x.PasswordIterations).IsRequired();

        builder.Property(x => x.Role).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.HasOne(x => x.Organization)
            .WithMany(o => o.Users)
            .HasForeignKey(x => x.OrganizationId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Soft-delete-aware case-insensitive unique email
        builder.HasIndex(x => x.NormalizedEmail)
            .IsUnique()
            .HasFilter("\"DeletedAtUtc\" IS NULL")
            .HasDatabaseName("UX_Users_NormalizedEmail_Active");

        builder.HasIndex(x => new { x.OrganizationId, x.Role })
            .HasDatabaseName("IX_Users_OrganizationId_Role");
    }
}
