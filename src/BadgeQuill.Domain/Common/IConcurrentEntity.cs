namespace BadgeQuill.Domain.Common;

/// <summary>
/// Marks workflow entities protected against lost updates via PostgreSQL's built-in
/// hidden xmin system column (IsRowVersion() in Npgsql EF Core).
/// </summary>
public interface IConcurrentEntity
{
    uint RowVersion { get; set; }
}
