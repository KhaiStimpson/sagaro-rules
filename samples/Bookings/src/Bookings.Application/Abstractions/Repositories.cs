using Bookings.Domain.Bookings;
using Bookings.Domain.Customers;
using Bookings.Domain.Tours;

namespace Bookings.Application.Abstractions;

public interface IBookingRepository
{
    Task<Booking?> FindAsync(BookingId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Booking>> ListForCustomerAsync(CustomerId customerId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Booking>> ListForSlotAsync(SlotId slotId, CancellationToken cancellationToken);

    void Add(Booking booking);
}

public interface ISlotRepository
{
    Task<Slot?> FindAsync(SlotId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Slot>> ListForTourAsync(TourId tourId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

public interface ITourRepository
{
    Task<Tour?> FindAsync(TourId id, CancellationToken cancellationToken);
}

public interface ICustomerRepository
{
    Task<Customer?> FindAsync(CustomerId id, CancellationToken cancellationToken);

    Task<bool> EmailExistsAsync(EmailAddress email, CancellationToken cancellationToken);

    void Add(Customer customer);
}

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
