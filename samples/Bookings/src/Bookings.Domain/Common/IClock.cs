namespace Bookings.Domain.Common;

/// <summary>The only way the app reads the time, so tests can fake it. Don't read the system clock directly (SR0001–SR0003).</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }

    DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);
}
