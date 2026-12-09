using Bookings.Application.Abstractions;
using Bookings.Domain.Bookings;
using Bookings.Domain.Customers;
using Bookings.Domain.Tours;
using Microsoft.EntityFrameworkCore;

namespace Bookings.Infrastructure.Persistence.Repositories;

internal sealed class BookingRepository(BookingsDbContext db) : IBookingRepository
{
    public Task<Booking?> FindAsync(BookingId id, CancellationToken cancellationToken) =>
        db.Bookings.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Booking>> ListForCustomerAsync(CustomerId customerId, CancellationToken cancellationToken) =>
        await db.Bookings.Where(b => b.CustomerId == customerId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Booking>> ListForSlotAsync(SlotId slotId, CancellationToken cancellationToken) =>
        await db.Bookings.Where(b => b.SlotId == slotId).ToListAsync(cancellationToken);

    public void Add(Booking booking) => db.Bookings.Add(booking);
}

internal sealed class SlotRepository(BookingsDbContext db) : ISlotRepository
{
    public Task<Slot?> FindAsync(SlotId id, CancellationToken cancellationToken) =>
        db.Slots.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Slot>> ListForTourAsync(TourId tourId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        await db.Slots
            .Where(s => s.TourId == tourId && s.StartsAt >= from && s.StartsAt < to)
            .OrderBy(s => s.StartsAt)
            .ToListAsync(cancellationToken);
}

internal sealed class TourRepository(BookingsDbContext db) : ITourRepository
{
    public Task<Tour?> FindAsync(TourId id, CancellationToken cancellationToken) =>
        db.Tours.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
}

internal sealed class CustomerRepository(BookingsDbContext db) : ICustomerRepository
{
    public Task<Customer?> FindAsync(CustomerId id, CancellationToken cancellationToken) =>
        db.Customers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<bool> EmailExistsAsync(EmailAddress email, CancellationToken cancellationToken) =>
        db.Customers.AnyAsync(c => c.Email == email, cancellationToken);

    public void Add(Customer customer) => db.Customers.Add(customer);
}
