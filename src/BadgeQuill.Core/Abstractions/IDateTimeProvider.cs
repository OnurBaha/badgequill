namespace BadgeQuill.Core.Abstractions;

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }

    /// <summary>
    /// Returns UTC time truncated to PostgreSQL timestamptz microsecond (1 µs) precision
    /// so canonical cryptographic signatures never drift after database round-trips.
    /// </summary>
    DateTime UtcNowMicrosecondPrecision { get; }
}
