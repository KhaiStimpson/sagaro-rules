using System.IO.Compression;
using Sagaro.Rules.Package.Tests.Infrastructure;

namespace Sagaro.Rules.Package.Tests;

/// <summary>
/// The Sagaro.Rules.Essentials pack end to end: samples/EssentialsConsumer references only it and Sagaro.Rules, both freshly
/// packed. Its projects target .NET, .NET Standard and .NET Framework, and only Contoso.Till switches on the console rule.
/// </summary>
[Trait("Category", "Integration")]
public sealed class EssentialsPackTests(PackageFixture fixture)
{
    [Theory]
    [InlineData("Contoso.Pricing", "SR5000", "SR5010", "SR5011", "SR5020")]
    [InlineData("Contoso.Legacy", "SR5000", "SR5010", "SR5011", "SR5020")]
    [InlineData("Contoso.Till", "SR5000", "SR5010", "SR5011", "SR5020", "SR5030")]
    [InlineData("Contoso.Pricing.Tests")]
    public async Task Given_a_repo_with_the_pack_When_building_Then_each_project_gets_the_rules_that_are_on_for_it(string project, params string[] ids)
    {
        ConsumerBuild build = await fixture.EssentialsConsumerAsync();

        build.Result.ExitCode.ShouldBe(0, build.Result.Output);
        build.Diagnostics.Where(d => d.Project == project).Select(d => d.Id).Order(StringComparer.Ordinal).ShouldBe(ids);
        build.Diagnostics.Where(d => d.Project == project).ShouldAllBe(d => d.Severity == "warning" && d.Message.Contains($"({d.Id}, pack Sagaro.Rules.Essentials: {d.Id}-", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Directory.Build.props", "<ManagePackageVersionsCentrally>", "<WarningsAsErrors>$(WarningsAsErrors);SR5000;SR5010;SR5011;SR5020</WarningsAsErrors><ManagePackageVersionsCentrally>")]
    [InlineData(".editorconfig", "", "root = true\n[*.cs]\ndotnet_diagnostic.SR5000.severity = error\ndotnet_diagnostic.SR5010.severity = error\n")]
    public async Task Given_a_baseline_and_the_rules_raised_to_errors_When_building_Then_it_passes_until_a_violation_is_added_and_then_fails_every_time(string file, string old, string @new)
    {
        RulePackRepo repo = await fixture.EssentialsRepoAsync();
        await repo.BuildAsync();
        await repo.SagaroInConsumerAsync("baseline", "--all", "EssentialsConsumer.slnx");
        _ = old.Length > 0 ? repo.WithEdit(file, old, @new) : repo.WithFile(file, @new);

        ConsumerBuild baselined = await repo.BuildIncrementallyAsync();
        repo.WithEdit("src/Shared/PriceFeed.cs", "ReadAt() => DateTimeOffset.UtcNow;", "ReadAt() => new[] { DateTimeOffset.UtcNow, DateTimeOffset.UtcNow }[1];");
        ConsumerBuild added = await repo.BuildIncrementallyAsync();
        ConsumerBuild unchanged = await repo.BuildIncrementallyAsync();

        baselined.Result.ExitCode.ShouldBe(0, baselined.Result.Output);
        baselined.Diagnostics.ShouldAllBe(d => d.Id == "SR5030"); // the CLI scans a linked file in one project, and this rule is on in another
        foreach (ConsumerBuild failed in new[] { added, unchanged })
        {
            failed.Result.ExitCode.ShouldBe(1, failed.Result.Output);
            failed.Diagnostics.Where(d => d.Id != "SR5030").Select(d => (d.Project, d.Severity, d.Id)).ShouldBe(
                [("Contoso.Legacy", "error", "SR5000"), ("Contoso.Pricing", "error", "SR5000"), ("Contoso.Till", "error", "SR5000")], ignoreOrder: true);
        }
    }

    [Fact]
    public async Task Given_the_packs_own_project_When_testing_Then_every_rules_examples_pass()
    {
        Dictionary<string, string?> noStore = new() { ["SAGARO_NO_STORE"] = "1" };
        string folder = Path.GetDirectoryName(RepoPaths.EssentialsProject)!;
        ProcessResult restore = await ChildProcess.DotNetAsync(folder, noStore, ["restore"]);
        restore.ExitCode.ShouldBe(0, restore.Output);

        ProcessResult test = await ChildProcess.DotNetAsync(folder, noStore, [RepoPaths.Cli, "test"]);

        test.ExitCode.ShouldBe(0, test.Output);
        test.Output.ShouldContain($"All {Directory.GetFiles(Path.Combine(folder, "sagaro", "rules")).Length} rules pass their examples.");
    }

    [Fact]
    public async Task Given_the_packed_pack_When_listing_its_entries_Then_it_holds_every_rule_the_props_and_the_readme_and_no_assembly()
    {
        PackedPackage pack = await fixture.EssentialsAsync();
        string rules = Path.Combine(Path.GetDirectoryName(RepoPaths.EssentialsProject)!, "sagaro", "rules");

        using ZipArchive archive = ZipFile.OpenRead(pack.Path);

        archive.Entries.Select(e => e.FullName).Where(n => !n.StartsWith("package/", StringComparison.Ordinal)).ShouldBe(
            [
                "[Content_Types].xml",
                "_rels/.rels",
                "build/Sagaro.Rules.Essentials.props",
                "buildTransitive/Sagaro.Rules.Essentials.props",
                "icon.png",
                "README.md",
                "Sagaro.Rules.Essentials.nuspec",
                .. Directory.GetFiles(rules).Select(f => "sagaro/rules/" + Path.GetFileName(f)),
            ],
            ignoreOrder: true);
        Nuspec nuspec = NuspecReader.Read(archive);
        nuspec.Value("developmentDependency").ShouldBe("true");
        nuspec.Element("dependencies").ShouldBeNull();
    }
}
