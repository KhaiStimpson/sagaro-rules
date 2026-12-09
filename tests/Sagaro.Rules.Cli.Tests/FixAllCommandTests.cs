using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class FixAllCommandTests
{
    private const string Validator = "src/Shop.Core/Customers/CustomerValidator.cs";

    [Fact]
    public async Task Given_replace_rule_violations_When_fixing_all_Then_every_file_is_rewritten_with_the_using_added_once()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");

        CliResult result = await SagaroCli.RunAsync(repo.Root, "fix-all");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("Made 3 fixes in 2 files.");
        result.Output.ShouldContain("SR0001: 3 fixes");
        string validator = repo.Read(Validator);
        validator.ShouldNotContain("IsNullOrWhiteSpace");
        validator.ShouldContain("if (name.IsBlank())");
        validator.Split("using Shop.Core.Extensions;").Length.ShouldBe(2);
        repo.Read("src/Shop.Core/Extensions/StringExtensions.cs").ShouldContain("string.IsNullOrWhiteSpace(value)");
    }

    [Fact]
    public async Task Given_a_dry_run_When_fixing_all_Then_a_unified_diff_is_printed_and_nothing_changes()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        string before = repo.Read(Validator);

        CliResult result = await SagaroCli.RunAsync(repo.Root, "fix-all", "--dry-run", "--rule", "SR0001");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("Would make 3 fixes in 2 files for SR0001 (dry run: nothing was changed).");
        result.Output.ShouldContain("--- a/" + Validator + "\n+++ b/" + Validator + "\n@@ ");
        result.Output.ShouldContain("-        if (string.IsNullOrWhiteSpace(name))\n+        if (name.IsBlank())");
        repo.Read(Validator).ShouldBe(before);
    }

    [Fact]
    public async Task Given_a_rule_without_violations_When_fixing_it_Then_nothing_is_fixed()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");

        CliResult result = await SagaroCli.RunAsync(repo.Root, "fix-all", "--rule", "SR0002");

        result.Output.ShouldBe("Nothing to fix for SR0002.\n");
    }
}
