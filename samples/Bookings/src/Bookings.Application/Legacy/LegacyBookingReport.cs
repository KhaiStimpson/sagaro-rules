using System.Globalization;
using System.Text;
using Bookings.Application.Abstractions;
using Bookings.Domain.Bookings;
using Bookings.Domain.Tours;

namespace Bookings.Application.Legacy;

// Ported from the old WebForms admin site in 2023. Still used by the finance export every night.
// TODO: replace with the reporting service (BOOK-412).
public class LegacyBookingReport
{
    private readonly IBookingRepository _bookings;
    private readonly ISlotRepository _slots;

    public LegacyBookingReport(IBookingRepository bookings, ISlotRepository slots)
    {
        _bookings = bookings;
        _slots = slots;
    }

    public async Task<string> BuildDailyCsvAsync(Slot[] slotsForDay, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Generated," + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        sb.AppendLine("Slot,Starts,Seats,Bookings,Revenue");

        foreach (var slot in slotsForDay)
        {
            var bookings = await _bookings.ListForSlotAsync(slot.Id, cancellationToken);
            var active = bookings.Where(b => b.Status != BookingStatus.Cancelled).ToList();
            if (active.Count() > 0)
            {
                var revenue = active.Sum(b => b.Total.Amount);
                sb.AppendLine($"{slot.Id},{slot.StartsAt:yyyy-MM-dd HH:mm},{slot.SeatsTaken},{active.Count},{revenue}");
            }
        }

        return sb.ToString();
    }

    public bool IsEndOfMonth()
    {
        var today = DateTime.Now.Date;
        return today.AddDays(1).Month != today.Month;
    }

    public string ReportFileName()
    {
        return $"bookings-{DateTime.Now:yyyyMMdd}.csv";
    }

    public async Task<int> CountUpcomingAsync(Slot[] slots, CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var slot in slots)
        {
            if (slot.StartsAt.LocalDateTime < DateTime.Now)
            {
                continue;
            }

            var bookings = await _bookings.ListForSlotAsync(slot.Id, cancellationToken);
            if (bookings.Count() > 0)
            {
                count++;
            }
        }

        Console.WriteLine("Upcoming slots with bookings: " + count);
        return count;
    }

    public static string CsvField(string? value)
    {
        if (value == null) return "";
        return value.Contains(',') ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
