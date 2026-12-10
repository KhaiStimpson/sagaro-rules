using Bookings.Domain.Common;

namespace Bookings.Infrastructure.Time;

/// <summary>The one place that reads the system clock. SR0001 excludes this file by scope.</summary>
internal sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
