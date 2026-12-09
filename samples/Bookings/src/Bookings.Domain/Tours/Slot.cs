using Bookings.Domain.Common;

namespace Bookings.Domain.Tours;

public readonly record struct SlotId(Guid Value)
{
    public static SlotId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

/// <summary>One run of a tour at a time, with a fixed number of seats.</summary>
public sealed class Slot
{
    public Slot(SlotId id, TourId tourId, DateTimeOffset startsAt, int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        Id = id;
        TourId = tourId;
        StartsAt = startsAt;
        Capacity = capacity;
    }

    public SlotId Id { get; }

    public TourId TourId { get; }

    public DateTimeOffset StartsAt { get; }

    public int Capacity { get; }

    public int SeatsTaken { get; private set; }

    public bool IsCancelled { get; private set; }

    public int SeatsLeft => Capacity - SeatsTaken;

    public bool HasStarted(DateTimeOffset now) => now >= StartsAt;

    public Result Reserve(int seats, DateTimeOffset now)
    {
        if (IsCancelled)
        {
            return Result.Failure(SlotErrors.Cancelled);
        }

        if (HasStarted(now))
        {
            return Result.Failure(SlotErrors.AlreadyStarted);
        }

        if (seats > SeatsLeft)
        {
            return Result.Failure(SlotErrors.NotEnoughSeats(SeatsLeft));
        }

        SeatsTaken += seats;
        return Result.Success();
    }

    public void Release(int seats)
    {
        if (seats > SeatsTaken)
        {
            throw new ArgumentOutOfRangeException(nameof(seats), seats, $"Only {SeatsTaken} seats are taken.");
        }

        SeatsTaken -= seats;
    }

    public void Cancel() => IsCancelled = true;
}

public static class SlotErrors
{
    public static readonly Error Cancelled = Error.Conflict("slot.cancelled", "This slot has been cancelled.");

    public static readonly Error AlreadyStarted = Error.Conflict("slot.started", "This slot has already started.");

    public static Error NotEnoughSeats(int left) => Error.Conflict("slot.full", $"Only {left} seats left.");

    public static Error NotFound(SlotId id) => Error.NotFound("slot.not_found", $"No slot {id}.");
}
