using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Time;

namespace BadgeQuill.Infrastructure.Time;

public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
    public DateTime UtcNowMicrosecondPrecision => DateTimePrecision.TruncateToMicroseconds(DateTime.UtcNow);
}
