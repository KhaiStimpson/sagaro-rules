using Bookings.Domain.Common;
using Bookings.Domain.Customers;
using Bookings.Domain.Tours;

namespace Bookings.Domain.Bookings;

public readonly record struct BookingId(Guid Value)
{
    public static BookingId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

public enum BookingStatus
{
    Pending,
    Confirmed,
    Cancelled,
}

public sealed class Booking
{
    /// <summary>Customers can cancel for free up to this long before the slot starts.</summary>
    public static readonly TimeSpan FreeCancellationWindow = TimeSpan.FromHours(48);

    private Booking(BookingId id, CustomerId customerId, SlotId slotId, int seats, Money total, DateTimeOffset createdAt)
    {
        Id = id;
        CustomerId = customerId;
        SlotId = slotId;
        Seats = seats;
        Total = total;
        CreatedAt = createdAt;
        Status = BookingStatus.Pending;
    }

    public BookingId Id { get; }

    public CustomerId CustomerId { get; }

    public SlotId SlotId { get; }

    public int Seats { get; }

    public Money Total { get; }

    public BookingStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public string? PaymentReference { get; private set; }

    public static Result<Booking> Create(Customer customer, Slot slot, Tour tour, int seats, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(customer);
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(tour);
        ArgumentNullException.ThrowIfNull(clock);

        if (seats <= 0)
        {
            return BookingErrors.SeatsMustBePositive;
        }

        Result reserved = slot.Reserve(seats, clock.UtcNow);
        if (reserved.IsFailure)
        {
            return reserved.Error;
        }

        return new Booking(BookingId.New(), customer.Id, slot.Id, seats, tour.PricePerPerson.Multiply(seats), clock.UtcNow);
    }

    public Result Confirm(string paymentReference)
    {
        if (Status != BookingStatus.Pending)
        {
            return Result.Failure(BookingErrors.NotPending(Status));
        }

        if (paymentReference.IsBlank())
        {
            return Result.Failure(BookingErrors.PaymentReferenceRequired);
        }

        PaymentReference = paymentReference;
        Status = BookingStatus.Confirmed;
        return Result.Success();
    }

    public bool IsRefundable(Slot slot, DateTimeOffset now) => slot.StartsAt - now >= FreeCancellationWindow;

    public void Cancel(Slot slot, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (Status == BookingStatus.Cancelled)
        {
            throw new InvalidOperationException("This booking is already cancelled.");
        }

        slot.Release(Seats);
        Status = BookingStatus.Cancelled;
        CancelledAt = now;
    }
}

public static class BookingErrors
{
    public static readonly Error SeatsMustBePositive = Error.Validation("booking.seats", "Book at least one seat.");

    public static readonly Error PaymentReferenceRequired = Error.Validation("booking.payment_reference", "A confirmed booking needs a payment reference.");

    public static Error NotPending(BookingStatus status) => Error.Conflict("booking.not_pending", $"The booking is {status}, not pending.");

    public static Error NotFound(BookingId id) => Error.NotFound("booking.not_found", $"No booking {id}.");
}
