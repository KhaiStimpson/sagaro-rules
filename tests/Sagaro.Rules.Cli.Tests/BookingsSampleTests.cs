using System.Diagnostics;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>
/// The dogfood sample's rules, run the way CI runs them: with each project's own references, so the forbid (EF Core)
/// and require (ASP.NET Core) examples bind too. Read-only: the sample is restored, never written.
/// </summary>
[Trait("Category", "Integration")]
public sealed class BookingsSampleTests
{
    private static readonly string BookingsRoot = Path.Combine(FindRepoRoot(), "samples", "Bookings");

    [Fact]
    public async Task Given_the_bookings_sample_When_testing_Then_every_rule_including_forbid_and_require_passes()
    {
        await RestoreAsync();

        CliResult result = await SagaroCli.RunAsync(BookingsRoot, "test");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("All ");
        result.Output.ShouldContain("PASS  SR0020");
        result.Output.ShouldContain("PASS  SR0021");
        result.Output.ShouldNotContain("FAIL  ", Case.Sensitive);
        result.Output.ShouldNotContain("SKIP  ", Case.Sensitive);
    }

    private static async Task RestoreAsync()
    {
        ProcessStartInfo start = new("dotnet", ["restore", "Bookings.slnx", "-p:NuGetAudit=false"])
        {
            WorkingDirectory = BookingsRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using Process process = Process.Start(start)!;
        string output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        process.ExitCode.ShouldBe(0, output);
    }

    private static string FindRepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SagaroRules.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("SagaroRules.sln not found above " + AppContext.BaseDirectory);
    }
}
