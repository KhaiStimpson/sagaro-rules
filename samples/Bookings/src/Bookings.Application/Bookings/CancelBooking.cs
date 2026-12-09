using Bookings.Application.Abstractions;
using Bookings.Domain.Bookings;
using Bookings.Domain.Common;
using Bookings.Domain.Tours;
using Microsoft.Extensions.Logging;

namespace Bookings.Application.Bookings;

public sealed record CancelBookingCommand(BookingId BookingId, string? Reason);

public sealed record CancelBookingResult(bool Refunded, Money RefundAmount);

public sealed partial class CancelBookingHandler(
    IBookingRepository bookings,
    ISlotRepository slots,
    IPaymentGateway payments,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<CancelBookingHandler> logger)
{
    public async Task<Result<CancelBookingResult>> HandleAsync(CancelBookingCommand command, CancellationToken cancellationToken)
    {
        if (command == null)
        {
            throw new ArgumentNullException(nameof(command));
        }

        Booking? booking = await bookings.FindAsync(command.BookingId, cancellationToken);
        if (booking is null)
        {
            return BookingErrors.NotFound(command.BookingId);
        }

        if (booking.Status == BookingStatus.Cancelled)
        {
            return Error.Conflict("booking.already_cancelled", "This booking is already cancelled.");
        }

        Slot? slot = await slots.FindAsync(booking.SlotId, cancellationToken);
        if (slot is null)
        {
            return SlotErrors.NotFound(booking.SlotId);
        }

        DateTimeOffset now = clock.UtcNow;
        bool refundable = booking.IsRefundable(slot, now);
        booking.Cancel(slot, now);

        if (refundable && booking.PaymentReference is { } reference)
        {
            await payments.RefundAsync(reference, booking.Total, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        LogCancelled(logger, booking.Id, refundable, command.Reason.TrimToNull() ?? "none given");

        return new CancelBookingResult(refundable, refundable ? booking.Total : Money.Zero(booking.Total.Currency));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} cancelled (refunded: {Refunded}, reason: {Reason})")]
    private static partial void LogCancelled(ILogger logger, BookingId bookingId, bool refunded, string reason);
}
