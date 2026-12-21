using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>
/// The dogfood sample's rules, run the way CI runs them: with each project's own references, so the forbid (EF Core)
/// and require (ASP.NET Core) examples bind too. Read-only: the sample is restored, never written.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BookingsSampleTests
{
    private static readonly string BookingsRoot = RepoFiles.PathOf("samples/Bookings");

    [Fact]
    public async Task Given_the_bookings_sample_When_testing_Then_every_rule_including_forbid_and_require_passes()
    {
        (int exitCode, string output) = await ChildProcess.DotNetAsync(BookingsRoot, "restore", "Bookings.slnx", "-p:NuGetAudit=false");
        exitCode.ShouldBe(0, output);

        CliResult result = await SagaroCli.RunAsync(BookingsRoot, "test");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("All ");
        result.Output.ShouldContain("PASS  SR0020");
        result.Output.ShouldContain("PASS  SR0021");
        result.Output.ShouldNotContain("FAIL  ", Case.Sensitive);
        result.Output.ShouldNotContain("SKIP  ", Case.Sensitive);
    }
}
