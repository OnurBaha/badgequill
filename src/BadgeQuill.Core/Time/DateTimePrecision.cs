namespace BadgeQuill.Core.Time;

public static class DateTimePrecision
{
    /// <summary>
    /// Truncates a UTC DateTime to microsecond (6-digit) precision to match PostgreSQL timestamptz.
    /// 1 microsecond = 10 ticks (1 tick = 100 nanoseconds).
    /// </summary>
    public static DateTime TruncateToMicroseconds(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
        var ticks = utc.Ticks - (utc.Ticks % 10);
        return new DateTime(ticks, DateTimeKind.Utc);
    }
}
