using Bookings.Application.Abstractions;
using Bookings.Domain.Bookings;
using Bookings.Domain.Customers;
using Bookings.Domain.Tours;

namespace Bookings.Application.Legacy;

// Runs from the old Windows scheduled task every 15 minutes. Synchronous because the scheduler host is.
public class LegacyReminderJob
{
    private readonly IBookingRepository _bookings;
    private readonly ICustomerRepository _customers;
    private readonly INotificationSender _notifications;

    public LegacyReminderJob(IBookingRepository bookings, ICustomerRepository customers, INotificationSender notifications)
    {
        _bookings = bookings;
        _customers = customers;
        _notifications = notifications;
    }

    public DateTime LastRun { get; private set; }

    public void Run(Slot[] slots)
    {
        if (slots == null) throw new ArgumentNullException(nameof(slots));

        foreach (var slot in slots)
        {
            var startsIn = slot.StartsAt.LocalDateTime - DateTime.Now;
            if (startsIn < TimeSpan.Zero || startsIn > TimeSpan.FromHours(24))
            {
                continue;
            }

            var bookings = _bookings.ListForSlotAsync(slot.Id, CancellationToken.None).Result;
            foreach (var booking in bookings.Where(b => b.Status == BookingStatus.Confirmed))
            {
                SendReminder(booking, slot);
            }
        }

        LastRun = DateTime.Now;
    }

    private void SendReminder(Booking booking, Slot slot)
    {
        Customer? customer = _customers.FindAsync(booking.CustomerId, CancellationToken.None).GetAwaiter().GetResult();
        if (customer == null)
        {
            return;
        }

        var body = $"See you at {slot.StartsAt.LocalDateTime:t} tomorrow! (sent {DateTime.Now:g})";
        _notifications.SendAsync(customer.Email.Value, "Your tour is tomorrow", body, CancellationToken.None).Wait();
    }
}
