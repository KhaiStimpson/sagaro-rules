using Bookings.Application.Abstractions;
using Bookings.Domain.Bookings;
using Bookings.Domain.Common;
using Bookings.Domain.Customers;
using Bookings.Domain.Tours;
using Microsoft.Extensions.Logging;

namespace Bookings.Application.Bookings;

public sealed record CreateBookingCommand(CustomerId CustomerId, SlotId SlotId, int Seats);

public sealed partial class CreateBookingHandler(
    ICustomerRepository customers,
    ISlotRepository slots,
    ITourRepository tours,
    IBookingRepository bookings,
    IPaymentGateway payments,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<CreateBookingHandler> logger)
{
    public async Task<Result<BookingId>> HandleAsync(CreateBookingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        Customer? customer = await customers.FindAsync(command.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound(command.CustomerId);
        }

        Slot? slot = await slots.FindAsync(command.SlotId, cancellationToken);
        if (slot is null)
        {
            return SlotErrors.NotFound(command.SlotId);
        }

        Tour? tour = await tours.FindAsync(slot.TourId, cancellationToken);
        if (tour is null || tour.IsRetired)
        {
            return SlotErrors.Cancelled;
        }

        IReadOnlyList<Booking> existing = await bookings.ListForCustomerAsync(customer.Id, cancellationToken);
        if (existing.Where(b => b.SlotId == slot.Id && b.Status != BookingStatus.Cancelled).Count() > 0)
        {
            LogDuplicateBooking(logger, customer.Id, slot.Id);
            return Error.Conflict("booking.duplicate", "You already have a booking for this slot.");
        }

        Result<Booking> created = Booking.Create(customer, slot, tour, command.Seats, clock);
        if (created.IsFailure)
        {
            return created.Error;
        }

        Booking booking = created.Value;
        ChargeOutcome charge = await payments.ChargeAsync(new ChargeRequest(booking.Id, booking.Total, customer.Email.Value), cancellationToken);
        if (!charge.Approved || charge.Reference.IsBlank())
        {
            LogPaymentDeclined(logger, booking.Id, charge.DeclineReason);
            return Error.Conflict("booking.payment_declined", charge.DeclineReason ?? "The payment was declined.");
        }

        Result confirmed = booking.Confirm(charge.Reference);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        bookings.Add(booking);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        LogBookingCreated(logger, booking.Id, customer.Id, booking.Seats);
        return booking.Id;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} created for customer {CustomerId} ({Seats} seats)")]
    private static partial void LogBookingCreated(ILogger logger, BookingId bookingId, CustomerId customerId, int seats);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Payment declined for booking {BookingId}: {Reason}")]
    private static partial void LogPaymentDeclined(ILogger logger, BookingId bookingId, string? reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Customer {CustomerId} tried to book slot {SlotId} twice")]
    private static partial void LogDuplicateBooking(ILogger logger, CustomerId customerId, SlotId slotId);
}
