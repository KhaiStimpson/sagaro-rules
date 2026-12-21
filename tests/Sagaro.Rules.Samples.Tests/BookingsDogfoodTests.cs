using System.Text.Json;

namespace Sagaro.Rules.Samples.Tests;

/// <summary>
/// samples/Bookings is the dogfood app: a layered booking system with the team's rules in .sagaro/rules (and a
/// Domain-only rule in its project folder) and violations planted where a real team's would be. Every Sagaro
/// diagnostic is pinned here, so a rule that stops firing, or starts firing somewhere new, fails the test.
/// The same table is in samples/Bookings/README.md.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BookingsDogfoodTests(BookingsBuild build)
{
    private const string Domain = "src/Bookings.Domain/";
    private const string Application = "src/Bookings.Application/";
    private const string Legacy = "src/Bookings.Application/Legacy/";
    private const string Infrastructure = "src/Bookings.Infrastructure/";
    private const string Api = "src/Bookings.Api/";

    /// <summary>Rule id, file (relative to samples/Bookings), line, SARIF level. "note" is info or suggestion.</summary>
    public static readonly SampleDiagnostic[] Expected =
    [
        // SR0001 in Legacy/ is baselined (.sagaro/baseline/SR0001.json), so only the newer code's hits are reported.
        new("SR0001", "warning", Infrastructure + "Persistence/BookingsDbContext.cs", 30),
        new("SR0001", "warning", Api + "Controllers/SlotsController.cs", 27),
        new("SR0001", "warning", Application + "Slots/SlotAvailabilityService.cs", 21),

        new("SR0010", "note", Application + "Customers/RegisterCustomer.cs", 38),
        new("SR0010", "note", Domain + "Customers/Customer.cs", 47),
        new("SR0010", "note", Infrastructure + "Rates/CurrencyRatesClient.cs", 12),

        new("SR0011", "warning", Legacy + "LegacyRefundCalculator.cs", 33),
        new("SR0011", "warning", Infrastructure + "Rates/CurrencyRatesClient.cs", 17),

        new("SR0012", "warning", Legacy + "LegacyRefundCalculator.cs", 34),
        new("SR0012", "warning", Legacy + "LegacyReminderJob.cs", 36),
        new("SR0012", "warning", Legacy + "LegacyReminderJob.cs", 48),
        new("SR0012", "warning", Infrastructure + "Rates/CurrencyRatesClient.cs", 18),
        // .Wait() on a Task<T>, which the $task:Task$ placeholder also covers.
        new("SR0012", "warning", Legacy + "LegacyRefundCalculator.cs", 41),
        new("SR0012", "warning", Legacy + "LegacyReminderJob.cs", 55),

        new("SR0014", "note", Application + "Bookings/CancelBooking.cs", 23),
        new("SR0014", "note", Legacy + "LegacyRefundCalculator.cs", 13),
        new("SR0014", "note", Legacy + "LegacyReminderJob.cs", 26),
        new("SR0014", "note", Infrastructure + "Payments/PaymentGatewayClient.cs", 25),

        new("SR0015", "warning", Api + "Controllers/CustomersController.cs", 36),
        new("SR0015", "warning", Application + "Bookings/CreateBooking.cs", 45),
        new("SR0015", "note", Legacy + "LegacyBookingReport.cs", 32),
        new("SR0015", "note", Legacy + "LegacyBookingReport.cs", 64),

        new("SR0016", "warning", Api + "Controllers/BookingsController.cs", 36),
        new("SR0016", "warning", Legacy + "LegacyBookingReport.cs", 70),

        new("SR0020", "warning", Domain + "Common/Money.cs", 1),
        new("SR0020", "warning", Domain + "Common/Money.cs", 6),

        new("SR0021", "warning", Api + "Controllers/PaymentWebhooksController.cs", 12),

        new("SR0030", "warning", Domain + "Bookings/Booking.cs", 100),
    ];

    [Fact]
    public void Given_the_legacy_clock_baseline_When_read_Then_it_holds_only_the_ten_legacy_clock_reads()
    {
        // These are reported as hidden, so they aren't in the SARIF and Expected can't pin them.
        using JsonDocument baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(BookingsBuild.SampleRoot, ".sagaro", "baseline", "SR0001.json")));

        string[] files = [.. baseline.RootElement.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("file").GetString()!)];

        files.CountBy(f => f).ShouldBe(
        [
            new(Legacy + "LegacyBookingReport.cs", 4),
            new(Legacy + "LegacyRefundCalculator.cs", 3),
            new(Legacy + "LegacyReminderJob.cs", 3),
        ], ignoreOrder: true);
    }

    [Fact]
    public async Task Given_the_bookings_app_When_built_Then_every_project_compiles()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        outcome.ExitCode.ShouldBe(0, outcome.Output);
    }

    [Fact]
    public async Task Given_the_planted_violations_When_built_Then_each_rule_fires_exactly_where_planted_and_nothing_else_is_reported()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        // Everything reported, SR9999 (an invalid rule file) included.
        string[] actual = [.. outcome.Diagnostics.Select(Describe)];
        string[] expected = [.. Expected.Select(Describe).Order(StringComparer.Ordinal)];
        actual.Order(StringComparer.Ordinal).ShouldBe(expected);
    }

    private static string Describe(SampleDiagnostic d) => $"{d.Id} {d.Level} {d.File}:{d.Line}";
}
