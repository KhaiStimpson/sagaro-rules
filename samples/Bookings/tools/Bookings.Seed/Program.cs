// Prints the SQL that seeds a dev database with a season of tours. A console app, so Console.WriteLine is fine here
// (SR0016 excludes tools/** by scope).
using System.Globalization;
using Bookings.Domain.Common;
using Bookings.Domain.Tours;

if (args.Length > 0 && args[0] is "-h" or "--help")
{
    Console.WriteLine("usage: bookings-seed [start-date yyyy-MM-dd] [weeks]");
    return 0;
}

DateOnly start = args.Length > 0 ? DateOnly.ParseExact(args[0], "yyyy-MM-dd", CultureInfo.InvariantCulture) : new DateOnly(2027, 1, 4);
int weeks = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 12;

Tour[] tours =
[
    new(TourId.New(), "Harbour walk", new Money(45m, "AUD"), TimeSpan.FromHours(2)),
    new(TourId.New(), "Sunrise kayak", new Money(89m, "AUD"), TimeSpan.FromHours(3)),
    new(TourId.New(), "Dumpling class", new Money(120m, "AUD"), TimeSpan.FromHours(2.5)),
];

foreach (Tour tour in tours)
{
    Console.WriteLine($"INSERT INTO tours (Id, Name, price_amount, price_currency, Duration, IsRetired) VALUES ('{tour.Id}', '{tour.Name}', {tour.PricePerPerson.Amount}, 'AUD', '{tour.Duration}', 0);");
    for (int day = 0; day < weeks * 7; day++)
    {
        DateTimeOffset startsAt = new(start.AddDays(day).ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(10));
        Console.WriteLine($"INSERT INTO slots (Id, TourId, StartsAt, Capacity, SeatsTaken, IsCancelled) VALUES ('{SlotId.New()}', '{tour.Id}', '{startsAt:O}', 12, 0, 0);");
    }
}

Console.Error.WriteLine($"Seeded {tours.Length} tours over {weeks} weeks.");
return 0;
