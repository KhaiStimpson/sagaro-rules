using Bookings.Domain.Bookings;
using Bookings.Domain.Tours;

namespace Bookings.Application.Legacy;

// The refund rules from before the 48-hour policy. Still used for bookings made before 2024-07-01.
public class LegacyRefundCalculator
{
    private static readonly DateTime PolicyChange = new(2024, 7, 1);

    public decimal RefundFor(Booking booking, Slot slot)
    {
        if (booking == null)
        {
            throw new ArgumentNullException(nameof(booking));
        }

        if (booking.CreatedAt.LocalDateTime >= PolicyChange)
        {
            return booking.IsRefundable(slot, DateTimeOffset.Now) ? booking.Total.Amount : 0m;
        }

        var hoursBefore = (slot.StartsAt.LocalDateTime - DateTime.Now).TotalHours;
        if (hoursBefore >= 72) return booking.Total.Amount;
        if (hoursBefore >= 24) return booking.Total.Amount / 2;
        return 0m;
    }

    public decimal ConvertToAud(decimal amount, string currency)
    {
        if (currency == "AUD") return amount;

        using var client = new HttpClient();
        var rate = client.GetStringAsync($"https://rates.example.com/latest?from={currency}&to=AUD").Result;
        return amount * decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture);
    }

    public bool IsLegacyBooking(Booking booking) => booking.CreatedAt.LocalDateTime < PolicyChange && DateTime.Now.Year < 2027;

    // Warms the rate cache before the nightly refund run; nobody reads the result.
    public void WarmRates(HttpClient rates) => rates.GetStringAsync("https://rates.example.com/latest?to=AUD").Wait();
}
