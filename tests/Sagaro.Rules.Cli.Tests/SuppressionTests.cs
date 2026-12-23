using Sagaro.Rules.Cli.Tests.Infrastructure;
using Sagaro.Rules.Core.Baselines;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>What the build leaves out because the code or the project suppresses it, the commands leave out too.</summary>
[Trait("Category", "Integration")]
public sealed class SuppressionTests
{
    private const string Clock = "src/Shop.Core/Clock.cs";
    private const string Client = "src/Shop.Web/OrderClient.cs";

    /// <summary>Every way to suppress in code. Only <c>Reported</c> has findings left: its second one, and the one after the restore.</summary>
    private const string SuppressedInCode = """
        using System.Diagnostics.CodeAnalysis;

        namespace Shop.Core
        {
            public class Clock
            {
        #pragma warning disable SR0002 // the reason
                public DateTime ByPragma() => DateTime.Now;
        #pragma warning restore SR0002

                [SuppressMessage("SagaroRules", "SR0002", Justification = "the reason")]
                public DateTime ByAttribute() => DateTime.Now;

                [SuppressMessage("SagaroRules", "SR0002:Don't use DateTime.Now")]
                public class ByAttributeOnTheType
                {
                    public DateTime Nested() => DateTime.Now;
                }

                public DateTime ByGlobalMember() => DateTime.Now;

                public DateTime Reported()
                {
        #pragma warning disable
                    DateTime first = DateTime.Now;
        #pragma warning restore
        #pragma warning disable SR0001 // another rule
                    DateTime second = DateTime.Now;
        #pragma warning restore SR0001
                    return first > second ? first : DateTime.Now;
                }
            }
        }

        namespace Shop.Core.Legacy
        {
            public class ByGlobalNamespace
            {
                public DateTime Now() => DateTime.Now;
            }
        }
        """;

    private const string GlobalSuppressions = """
        using System.Diagnostics.CodeAnalysis;

        [assembly: SuppressMessage("SagaroRules", "SR0002", Scope = "member", Target = "~M:Shop.Core.Clock.ByGlobalMember~System.DateTime")]
        [assembly: SuppressMessage("SagaroRules", "SR0002", Scope = "namespaceanddescendants", Target = "~N:Shop.Core.Legacy")]
        """;

    [Fact]
    public async Task Given_code_suppressed_every_way_When_checking_and_baselining_Then_only_the_rest_is_reported_and_recorded()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        repo.Write(Clock, SuppressedInCode);
        repo.Write("src/Shop.Core/GlobalSuppressions.cs", GlobalSuppressions);

        CliResult check = await SagaroCli.RunAsync(repo.Root, "check", "--files", Clock);
        CliResult baseline = await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002");
        CliResult status = await SagaroCli.RunAsync(repo.Root, "baseline", "status");

        check.Output.Split('\n').Where(l => l.StartsWith(Clock, StringComparison.Ordinal)).Select(l => l.Split(':')[0]).ShouldBe([Clock + "(28,31)", Clock + "(30,45)"], check.ToString());
        baseline.Output.ShouldStartWith("SR0002: baselined 4 violations in 3 files");

        // The analyzer counts identical code before anything is suppressed, so the entries are the second and third, not the first two.
        Baseline recorded = BaselineFile.Parse(repo.Read(".sagaro/baseline/SR0002.json"), "SR0002").Baseline!;
        recorded.Entries.Where(e => e.File == Clock).Select(e => e.Fingerprint)
            .ShouldBe([Reported(1), Reported(2)], ignoreOrder: true);
        status.Output.ShouldContain("SR0002: 4 baselined → 4 (0 fixed).\n");
    }

    [Theory]
    [InlineData("NoWarn", "Directory.Build.props", "<Project><PropertyGroup><NoWarn>$(NoWarn);SR0003</NoWarn></PropertyGroup></Project>")]
    [InlineData(".editorconfig severity none", ".editorconfig", "root = true\n[OrderClient.cs]\ndotnet_diagnostic.SR0003.severity = none\n")]
    public async Task Given_a_rule_the_project_switches_off_When_checking_Then_it_is_not_reported(string how, string file, string text)
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        repo.Write(file, text);

        CliResult check = await SagaroCli.RunAsync(repo.Root, "check");

        check.ExitCode.ShouldBe(ExitCodes.Ok, how + "\n" + check);
        check.Output.ShouldNotContain("SR0003");
        check.Output.ShouldContain("SR0002");
    }

    [Fact]
    public async Task Given_a_baselined_line_that_is_now_suppressed_When_updating_Then_its_entry_goes_and_is_not_called_fixed()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        (await SagaroCli.RunAsync(repo.Root, "baseline", "SR0003")).ExitCode.ShouldBe(ExitCodes.Ok);
        const string Create = "    public HttpClient Create() => new HttpClient();";
        repo.Write(Client, repo.Read(Client).Replace(Create, "#pragma warning disable SR0003 // the reason\n" + Create + "\n#pragma warning restore SR0003", StringComparison.Ordinal));

        CliResult status = await SagaroCli.RunAsync(repo.Root, "baseline", "status");
        CliResult update = await SagaroCli.RunAsync(repo.Root, "baseline", "SR0003", "--update");
        CliResult after = await SagaroCli.RunAsync(repo.Root, "baseline", "status");

        status.ExitCode.ShouldBe(ExitCodes.Ok, status.ToString());
        status.Output.ShouldStartWith("0 of 1 baselined violations remain (0 fixed, 1 suppressed) across 1 baseline.\n");
        status.Output.ShouldContain("Shrink the files with: sagaro-rules baseline --all --update");
        update.Output.ShouldBe("SR0003: 1 baselined → 0 (0 fixed, 1 suppressed).\n");
        after.ExitCode.ShouldBe(ExitCodes.Ok, after.ToString()); // an error rule, and the suppressed line isn't new
        after.Output.ShouldContain("SR0003: 0 baselined → 0 (0 fixed).\n");
    }

    [Fact]
    public async Task Given_a_suppressed_violation_of_a_replace_rule_When_fixing_all_Then_that_line_is_left_alone()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        const string Email = "        return !string.IsNullOrWhiteSpace(email);";
        const string Validator = "src/Shop.Core/Customers/CustomerValidator.cs";
        repo.Write(Validator, repo.Read(Validator).Replace(Email, "#pragma warning disable SR0001 // the reason\n" + Email + "\n#pragma warning restore SR0001", StringComparison.Ordinal));

        CliResult result = await SagaroCli.RunAsync(repo.Root, "fix-all", "--rule", "SR0001");

        result.Output.ShouldStartWith("Made 2 fixes in 2 files");
        repo.Read(Validator).ShouldContain(Email);
        repo.Read(Validator).ShouldContain("if (name.IsBlank())");
    }

    private static string Reported(int occurrence) => BaselineFingerprint.Compute("SR0002", Clock, "Clock.Reported", "DateTime . Now", occurrence);
}
