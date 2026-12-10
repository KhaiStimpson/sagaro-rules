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

    /// <summary>The Legacy/ clock reads recorded in .sagaro/baseline/SR0001.json: reported as hidden, so not in the SARIF.</summary>
    public static readonly SampleDiagnostic[] Baselined =
    [
        new("SR0001", "hidden", Legacy + "LegacyBookingReport.cs", 25),
        new("SR0001", "hidden", Legacy + "LegacyBookingReport.cs", 44),
        new("SR0001", "hidden", Legacy + "LegacyBookingReport.cs", 50),
        new("SR0001", "hidden", Legacy + "LegacyBookingReport.cs", 58),
        new("SR0001", "hidden", Legacy + "LegacyRefundCalculator.cs", 20),
        new("SR0001", "hidden", Legacy + "LegacyRefundCalculator.cs", 23),
        new("SR0001", "hidden", Legacy + "LegacyRefundCalculator.cs", 38),
        new("SR0001", "hidden", Legacy + "LegacyReminderJob.cs", 30),
        new("SR0001", "hidden", Legacy + "LegacyReminderJob.cs", 43),
        new("SR0001", "hidden", Legacy + "LegacyReminderJob.cs", 54),
    ];

    [Fact]
    public async Task Given_the_legacy_clock_baseline_When_built_Then_baselined_hits_are_hidden_and_the_rest_still_warn()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        outcome.Diagnostics.Where(d => d.Id == "SR0001").Select(d => d.File).ShouldNotContain(f => f.StartsWith(Legacy, StringComparison.Ordinal));
        outcome.Diagnostics.Count(d => d.Id == "SR0001" && d.Level == "warning").ShouldBe(3);

        string baseline = File.ReadAllText(Path.Combine(BookingsBuild.SampleRoot, ".sagaro", "baseline", "SR0001.json"));
        string[] files = [.. System.Text.RegularExpressions.Regex.Matches(baseline, "\"file\": \"([^\"]+)\"").Select(m => m.Groups[1].Value)];
        files.Length.ShouldBe(Baselined.Length);
        files.ShouldAllBe(f => f.StartsWith(Legacy, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_the_bookings_app_When_built_Then_every_project_compiles()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        outcome.ExitCode.ShouldBe(0, outcome.Output);
    }

    [Fact]
    public async Task Given_the_bookings_rules_When_built_Then_no_rule_file_is_reported_as_invalid()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        outcome.Diagnostics.Where(d => d.Id == "SR9999").ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_the_planted_violations_When_built_Then_each_rule_fires_exactly_where_planted()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        string[] actual = [.. outcome.Diagnostics.Where(d => d.Id != "SR9999").Select(Describe)];
        string[] expected = [.. Expected.Select(Describe).Order(StringComparer.Ordinal)];
        actual.Order(StringComparer.Ordinal).ShouldBe(expected);
    }

    [Fact]
    public async Task Given_scope_excludes_When_built_Then_excluded_files_are_not_reported()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        outcome.Diagnostics.ShouldNotContain(d => d.File.Contains("/Migrations/", StringComparison.Ordinal));
        outcome.Diagnostics.ShouldNotContain(d => d.File.EndsWith("SystemClock.cs", StringComparison.Ordinal));
        outcome.Diagnostics.ShouldNotContain(d => d.File.StartsWith("tools/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_typed_task_placeholder_When_a_dto_has_its_own_Result_property_Then_it_is_not_reported()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        outcome.Diagnostics.ShouldNotContain(d => d.Id == "SR0012" && d.File.EndsWith("PaymentGatewayClient.cs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_Task_typed_placeholder_When_Wait_is_called_on_a_Task_of_T_Then_it_is_reported()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        outcome.Diagnostics.ShouldContain(d => d.Id == "SR0012" && d.File == Legacy + "LegacyRefundCalculator.cs" && d.Line == 41);
    }

    [Fact]
    public async Task Given_one_clock_rule_with_four_patterns_When_built_Then_every_clock_read_is_reported_under_its_id()
    {
        BuildOutcome outcome = await build.OutcomeAsync();

        // 13 clock reads: 3 reported, 10 in Legacy/ baselined (hidden, so not in the SARIF).
        (outcome.Diagnostics.Count(d => d.Id == "SR0001") + Baselined.Length).ShouldBe(13);
    }

    private static string Describe(SampleDiagnostic d) => $"{d.Id} {d.Level} {d.File}:{d.Line}";
}
