using Bookings.Domain.Common;
using Bookings.Domain.Tours;

namespace Bookings.Domain.Bookings;

/// <summary>Group discounts: the business rule marketing keeps tweaking.</summary>
public static class BookingPolicy
{
    public const int GroupSize = 6;

    public const decimal GroupDiscount = 0.10m;

    public static Money PriceFor(Tour tour, int seats)
    {
        ArgumentNullException.ThrowIfNull(tour);
        Money full = tour.PricePerPerson.Multiply(seats);
        return seats >= GroupSize ? full with { Amount = decimal.Round(full.Amount * (1 - GroupDiscount), 2) } : full;
    }

    public static bool HasAnyActive(IEnumerable<Booking> bookings) => bookings.Any(b => b.Status != BookingStatus.Cancelled);
}
