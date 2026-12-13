namespace BadgeQuill.Domain.Common;

/// <summary>
/// Base class for all entities including append-only logs and immutable snapshots.
/// Uses UUIDv7 (time-ordered) primary keys to prevent PostgreSQL B-tree index fragmentation.
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTime CreatedAtUtc { get; set; }
}
