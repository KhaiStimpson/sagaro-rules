using Bookings.Application.Abstractions;
using Bookings.Domain.Bookings;
using Bookings.Domain.Common;
using Bookings.Domain.Customers;

namespace Bookings.Application.Bookings;

public sealed record BookingSummary(BookingId Id, Guid SlotId, int Seats, string Total, BookingStatus Status, DateTimeOffset CreatedAt);

public sealed class GetCustomerBookingsHandler(ICustomerRepository customers, IBookingRepository bookings)
{
    public async Task<Result<IReadOnlyList<BookingSummary>>> HandleAsync(CustomerId customerId, bool includeCancelled, CancellationToken cancellationToken)
    {
        Customer? customer = await customers.FindAsync(customerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound(customerId);
        }

        IReadOnlyList<Booking> all = await bookings.ListForCustomerAsync(customerId, cancellationToken);
        List<BookingSummary> summaries = [.. all
            .Where(b => includeCancelled || b.Status != BookingStatus.Cancelled)
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => new BookingSummary(b.Id, b.SlotId.Value, b.Seats, b.Total.ToString(), b.Status, b.CreatedAt))];

        return summaries;
    }
}
