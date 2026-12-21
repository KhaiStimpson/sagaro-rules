using Sagaro.Rules.Cli.Tests.Infrastructure;
using Sagaro.Rules.Core.Baselines;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class BaselineCommandTests(SharedShop shop) : IClassFixture<SharedShop>
{
    private const string Validator = "src/Shop.Core/Customers/CustomerValidator.cs";
    private const string Client = "src/Shop.Web/OrderClient.cs";

    private static Baseline ReadBaseline(FixtureRepo repo, string id) =>
        BaselineFile.Parse(repo.Read($".sagaro/baseline/{id}.json"), id).Baseline!;

    [Fact]
    public async Task Given_violations_When_baselining_a_rule_Then_each_is_recorded_with_its_file_and_fingerprint()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");

        CliResult result = await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("SR0002: baselined 2 violations in 2 files (.sagaro/baseline/SR0002.json).");
        Baseline baseline = ReadBaseline(repo, "SR0002");
        baseline.Entries.Select(e => (e.File, e.Snippet)).ShouldBe([(Validator, "DateTime.Now"), (Client, "DateTime.Now")]);
        baseline.Entries[0].Fingerprint.ShouldBe(BaselineFingerprint.Compute("SR0002", Validator, "CustomerValidator.Stamp", "DateTime . Now", 0));
    }

    [Fact]
    public async Task Given_a_baseline_When_lines_shift_above_a_violation_Then_status_still_counts_it_as_baselined()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        (await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002")).ExitCode.ShouldBe(ExitCodes.Ok);
        repo.Write(Validator, "// moved down\n\n\n" + repo.Read(Validator).Replace("    public DateTime Stamp()", "    // a comment\n\n    public DateTime Stamp()", StringComparison.Ordinal));

        CliResult result = await SagaroCli.RunAsync(repo.Root, "baseline", "status");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldContain("SR0002: 2 baselined → 2 (0 fixed).\n");
    }

    [Fact]
    public async Task Given_a_baseline_When_an_identical_violation_is_added_in_the_same_file_Then_it_is_new()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        (await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002")).ExitCode.ShouldBe(ExitCodes.Ok);
        repo.Write(Validator, WithAnotherNow(repo.Read(Validator)));

        CliResult result = await SagaroCli.RunAsync(repo.Root, "baseline", "status");

        result.Output.ShouldContain("SR0002: 2 baselined → 2 (0 fixed). 1 new violation is NOT baselined.");
    }

    [Fact]
    public async Task Given_a_fixed_violation_When_updating_Then_the_baseline_shrinks_and_never_grows()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        (await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002")).ExitCode.ShouldBe(ExitCodes.Ok);
        repo.Write(Client, repo.Read(Client).Replace("DateTime.Now", "DateTime.UtcNow", StringComparison.Ordinal));
        repo.Write(Validator, WithAnotherNow(repo.Read(Validator)));

        CliResult result = await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002", "--update");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldBe("SR0002: 2 baselined → 1 (1 fixed). 1 new violation is NOT baselined.\n");
        ReadBaseline(repo, "SR0002").Entries.ShouldHaveSingleItem().File.ShouldBe(Validator);
    }

    [Fact]
    public async Task Given_an_existing_baseline_When_baselining_again_without_update_Then_it_refuses()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        (await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002")).ExitCode.ShouldBe(ExitCodes.Ok);

        CliResult result = await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002");

        result.ExitCode.ShouldBe(ExitCodes.UsageError);
        result.Error.ShouldContain("SR0002 already has a baseline (2 violations). Use --update to shrink it");
    }

    [Fact]
    public async Task Given_rules_with_and_without_baselines_When_baselining_all_Then_each_rule_with_violations_gets_one_and_existing_ones_are_kept()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        repo.Write(".sagaro/rules/SR0009-unused.yaml", "id: SR0009\ntitle: \"No Beep\"\nseverity: warning\nmessage: \"No\"\nmatch: \"System.Console.Beep()\"\n");
        (await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002")).ExitCode.ShouldBe(ExitCodes.Ok);
        repo.Write(Validator, WithAnotherNow(repo.Read(Validator)));

        CliResult result = await SagaroCli.RunAsync(repo.Root, "baseline", "--all");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldBe("""
            SR0001: baselined 3 violations in 2 files (.sagaro/baseline/SR0001.json). They're reported as hidden; new ones keep the rule's severity.
            SR0002: already baselined; skipped (use --update to shrink it).
            SR0003: baselined 1 violation in 1 file (.sagaro/baseline/SR0003.json). They're reported as hidden; new ones keep the rule's severity.

            """.ReplaceLineEndings("\n"));
        ReadBaseline(repo, "SR0001").Entries.Count.ShouldBe(3);
        ReadBaseline(repo, "SR0002").Entries.Count.ShouldBe(2);
        repo.Exists(".sagaro/baseline/SR0009.json").ShouldBeFalse();
    }

    [Theory]
    [InlineData("SR0002", "--force")]
    [InlineData("--all", "--force")]
    public async Task Given_a_baseline_and_a_new_violation_When_forcing_Then_it_is_recorded_again_with_the_new_one(params string[] arguments)
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        (await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002")).ExitCode.ShouldBe(ExitCodes.Ok);
        repo.Write(Validator, WithAnotherNow(repo.Read(Validator)));

        CliResult result = await SagaroCli.RunAsync(repo.Root, ["baseline", .. arguments]);

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldContain("SR0002: baselined 3 violations in 2 files (.sagaro/baseline/SR0002.json).");
        ReadBaseline(repo, "SR0002").Entries.Select(e => e.File).ShouldBe([Validator, Validator, Client]);
    }

    [Fact]
    public async Task Given_a_baseline_that_cant_be_read_When_baselining_Then_it_refuses_until_forced()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        repo.Write(".sagaro/baseline/SR0002.json", "not json");

        CliResult refused = await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002");
        string kept = repo.Read(".sagaro/baseline/SR0002.json");
        CliResult forced = await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002", "--force");

        refused.ExitCode.ShouldBe(ExitCodes.UsageError);
        refused.Error.ShouldContain("SR0002: the baseline can't be read (");
        refused.Error.ShouldContain("Fix it, or re-record it with --force.");
        kept.ShouldBe("not json");
        forced.ExitCode.ShouldBe(ExitCodes.Ok, forced.ToString());
        ReadBaseline(repo, "SR0002").Entries.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("Give one rule id")]
    [InlineData("Give one rule id", "SR0002", "--all")]
    [InlineData("Give one rule id", "SR0002", "--update", "--force")]
    [InlineData("No project runs a rule SR0999.", "SR0999")]
    [InlineData("SR0002 has no baseline to update.", "SR0002", "--update")]
    [InlineData("--store needs the user rule store", "SR0002", "--store")]
    public async Task Given_arguments_that_dont_fit_When_baselining_Then_it_is_a_usage_error_and_nothing_is_written(string error, params string[] arguments)
    {
        CliResult result = await SagaroCli.RunAsync(shop.Repo.Root, ["baseline", .. arguments]);

        result.ExitCode.ShouldBe(ExitCodes.UsageError, result.ToString());
        result.Error.ShouldContain(error);
        Directory.Exists(shop.Repo.PathOf(".sagaro/baseline")).ShouldBeFalse();
    }

    private static string WithAnotherNow(string validator) =>
        validator.Replace("public DateTime Stamp() => DateTime.Now;", "public DateTime Stamp() => DateTime.Now;\n\n    public DateTime Later() => DateTime.Now;", StringComparison.Ordinal);
}
