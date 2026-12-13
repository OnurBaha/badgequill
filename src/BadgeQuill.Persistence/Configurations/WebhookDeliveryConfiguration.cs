using BadgeQuill.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BadgeQuill.Persistence.Configurations;

public sealed class WebhookDeliveryConfiguration : IEntityTypeConfiguration<WebhookDelivery>
{
    public void Configure(EntityTypeBuilder<WebhookDelivery> builder)
    {
        builder.ToTable("WebhookDeliveries");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.EventType).IsRequired().HasMaxLength(100);
        builder.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'{}'::jsonb");
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(2000);

        builder.HasOne(x => x.Organization)
            .WithMany()
            .HasForeignKey(x => x.OrganizationId)
            .OnDelete(DeleteBehavior.Restrict);

        // Tenant-enforced composite FK: deliveries must match the endpoint's owning organization
        builder.HasOne(x => x.WebhookEndpoint)
            .WithMany(e => e.Deliveries)
            .HasPrincipalKey(e => new { e.OrganizationId, e.Id })
            .HasForeignKey(d => new { d.OrganizationId, d.WebhookEndpointId })
            .OnDelete(DeleteBehavior.Restrict);

        // Compact partial index powering WebhookDispatcherWorker outbox polling
        builder.HasIndex(x => new { x.Status, x.NextRetryAtUtc })
            .HasFilter("\"Status\" IN ('Pending', 'Retrying')")
            .HasDatabaseName("IX_WebhookDeliveries_OutboxQueue");

        builder.HasIndex(x => new { x.OrganizationId, x.CreatedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName("IX_WebhookDeliveries_Org_CreatedAtDesc");
    }
}
