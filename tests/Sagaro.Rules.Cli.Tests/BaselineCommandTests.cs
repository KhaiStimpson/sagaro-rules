using Sagaro.Rules.Cli.Tests.Infrastructure;
using Sagaro.Rules.Core.Baselines;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class BaselineCommandTests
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
        repo.Write(Validator, repo.Read(Validator).Replace("public DateTime Stamp() => DateTime.Now;", "public DateTime Stamp() => DateTime.Now;\n\n    public DateTime Later() => DateTime.Now;", StringComparison.Ordinal));

        CliResult result = await SagaroCli.RunAsync(repo.Root, "baseline", "status");

        result.Output.ShouldContain("SR0002: 2 baselined → 2 (0 fixed). 1 new violation is NOT baselined.");
    }

    [Fact]
    public async Task Given_a_fixed_violation_When_updating_Then_the_baseline_shrinks_and_never_grows()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        (await SagaroCli.RunAsync(repo.Root, "baseline", "SR0002")).ExitCode.ShouldBe(ExitCodes.Ok);
        repo.Write(Client, repo.Read(Client).Replace("DateTime.Now", "DateTime.UtcNow", StringComparison.Ordinal));
        repo.Write(Validator, repo.Read(Validator).Replace("public DateTime Stamp() => DateTime.Now;", "public DateTime Stamp() => DateTime.Now;\n\n    public DateTime Later() => DateTime.Now;", StringComparison.Ordinal));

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
}
