using Bookings.Application.Abstractions;
using Bookings.Domain.Common;
using Bookings.Domain.Tours;

namespace Bookings.Application.Slots;

public sealed record SlotAvailability(SlotId SlotId, DateTimeOffset StartsAt, int SeatsLeft);

public sealed class SlotAvailabilityService(ITourRepository tours, ISlotRepository slots)
{
    public static readonly TimeSpan BookingHorizon = TimeSpan.FromDays(90);

    public async Task<Result<IReadOnlyList<SlotAvailability>>> ForTourAsync(TourId tourId, int seats, CancellationToken cancellationToken)
    {
        Tour? tour = await tours.FindAsync(tourId, cancellationToken);
        if (tour is null || tour.IsRetired)
        {
            return Error.NotFound("tour.not_found", $"No tour {tourId}.");
        }

        DateTimeOffset from = DateTimeOffset.UtcNow;
        IReadOnlyList<Slot> candidates = await slots.ListForTourAsync(tourId, from, from + BookingHorizon, cancellationToken);

        List<SlotAvailability> open = [.. candidates
            .Where(s => !s.IsCancelled && !s.HasStarted(from) && s.SeatsLeft >= seats)
            .OrderBy(s => s.StartsAt)
            .Select(s => new SlotAvailability(s.Id, s.StartsAt, s.SeatsLeft))];

        return open;
    }

    public static bool IsNearlyFull(Slot slot) => slot.SeatsLeft * 5 <= slot.Capacity;
}
