using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class WebhookEndpointConfiguration : IEntityTypeConfiguration<WebhookEndpoint>
{
    public void Configure(EntityTypeBuilder<WebhookEndpoint> builder)
    {
        builder.ToTable("WebhookEndpoints");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        // Alternate key enabling tenant-scoped composite FK from WebhookDeliveries
        builder.HasAlternateKey(x => new { x.OrganizationId, x.Id })
            .HasName("AK_WebhookEndpoints_Org_Id");

        builder.Property(x => x.Url).IsRequired().HasMaxLength(500);
        builder.Property(x => x.SigningSecretEncrypted).IsRequired().HasColumnType("text");
        builder.Property(x => x.SubscribedEventsJson)
            .HasColumnType("jsonb")
            .IsRequired()
            .HasDefaultValueSql("'[]'::jsonb");

        builder.HasOne(x => x.Organization)
            .WithMany(o => o.WebhookEndpoints)
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.OrganizationId, x.IsActive })
            .HasDatabaseName("IX_WebhookEndpoints_Org_IsActive");
    }
}
