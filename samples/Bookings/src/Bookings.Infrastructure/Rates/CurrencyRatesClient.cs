using System.Globalization;

namespace Bookings.Infrastructure.Rates;

/// <summary>Shows prices in the visitor's currency on the tour page. Added in a hurry for the summer campaign.</summary>
public sealed class CurrencyRatesClient
{
    private const string Endpoint = "https://rates.example.com/latest";

    public decimal GetRate(string from, string to)
    {
        if (string.IsNullOrWhiteSpace(from) || from == to)
        {
            return 1m;
        }

        HttpClient client = new HttpClient();
        string body = client.GetStringAsync(new Uri($"{Endpoint}?from={from}&to={to}")).Result;
        return decimal.Parse(body, CultureInfo.InvariantCulture);
    }
}
