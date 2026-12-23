using System.IO.Compression;
using Sagaro.Rules.Package.Tests.Infrastructure;

namespace Sagaro.Rules.Package.Tests;

/// <summary>
/// Rule packs end to end (docs/packs.md): samples/RulePack's pack, packed and restored from a local folder, in a repo that
/// only references it and Sagaro.Rules, seen by a real dotnet build and the real CLI.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RulePackTests(PackageFixture fixture)
{
    private const string Now = "Basket.cs(5,36) SR8900: Use DateTime.UtcNow instead of DateTime.Now (SR8900, pack Contoso.Rules.Sample: SR8900-no-datetime-now.yaml)";

    [Fact]
    public async Task Given_a_repo_with_only_the_two_package_references_When_building_Then_the_packs_enabled_rules_are_reported_by_pack()
    {
        RulePackRepo repo = (await fixture.RulePackRepoAsync()).WithoutOwnRules();

        string[] reported = await repo.BuildAsync();

        reported.ShouldBe([
            Now,
            "Basket.cs(9,41) SR8902: Inject IHttpClientFactory instead of new HttpClient() (SR8902, pack Contoso.Rules.Sample: SR8902-no-new-httpclient.yaml)",
            "Basket.cs(11,28) SR8903: Leave garbage collection to the runtime (SR8903, pack Contoso.Rules.Sample: SR8903-no-gc-collect.yaml)",
            "Refunds.cs(5,41) SR8902: Inject IHttpClientFactory instead of new HttpClient() (SR8902, pack Contoso.Rules.Sample: SR8902-no-new-httpclient.yaml)",
        ], ignoreOrder: true);
    }

    [Fact]
    public async Task Given_repo_and_project_files_with_pack_ids_When_building_and_checking_Then_both_report_the_same_and_the_nearest_layer_wins()
    {
        RulePackRepo repo = await fixture.RulePackRepoAsync();

        string[] built = await repo.BuildAsync();
        string[] check = await repo.CheckAsync();

        built.ShouldBe([
            Now,
            "Basket.cs(7,39) SR8901: Use ILogger instead of Console.WriteLine (SR8901, pack Contoso.Rules.Sample: SR8901-no-console-writeline.yaml)", // off in the pack, on in the repo
            "Basket.cs(9,41) SR8902: Use the repo's ApiClients.Create() instead of new HttpClient() (SR8902, SR8902-no-new-httpclient.yaml)", // repo over pack
            "Refunds.cs(5,41) SR8902: Backoffice calls go through AuditedHttp, not new HttpClient() (SR8902, SR8902-no-new-httpclient.yaml)", // project over both
        ], ignoreOrder: true); // and no SR8903: the repo switches it off
        check.ShouldBe(built);
    }

    [Fact]
    public async Task Given_a_baseline_of_the_packs_findings_When_code_is_added_Then_the_build_and_the_CLI_report_only_the_new_finding()
    {
        RulePackRepo repo = (await fixture.RulePackRepoAsync()).WithoutOwnRules();
        await repo.BuildAsync();
        await repo.SagaroInConsumerAsync("baseline", "--all", "PackConsumer.slnx");
        Directory.GetFiles(repo.Baselines).Length.ShouldBe(3);
        (await repo.BuildAsync()).ShouldBeEmpty();

        repo.WithFile("src/Contoso.Storefront/Order.cs", "namespace Contoso.Storefront;\n\npublic sealed class Order\n{\n    public DateTime PlacedAt() => DateTime.Now;\n}\n");

        string[] built = await repo.BuildAsync();
        built.ShouldHaveSingleItem().ShouldStartWith("Order.cs(5,35) SR8900:");
        (await repo.CheckAsync()).ShouldBe(built);
    }

    [Fact]
    public async Task Given_suppressed_code_When_building_and_checking_Then_both_leave_it_out_and_a_baseline_of_the_rest_matches_the_build()
    {
        RulePackRepo repo = (await fixture.RulePackRepoAsync()).WithoutOwnRules()
            .WithFile("src/Contoso.Storefront/Suppressed.cs", """
                using System.Diagnostics.CodeAnalysis;

                [assembly: SuppressMessage("SagaroRules", "SR8900", Scope = "member", Target = "~M:Contoso.Storefront.Suppressed.Globally~System.DateTime")]

                namespace Contoso.Storefront;

                public sealed class Suppressed
                {
                    public DateTime Globally() => DateTime.Now;

                    [SuppressMessage("SagaroRules", "SR8900")]
                    public DateTime ByAttribute() => DateTime.Now;

                    public DateTime OnlyTheFirst()
                    {
                #pragma warning disable SR8900 // the reason
                        DateTime first = DateTime.Now;
                #pragma warning restore SR8900
                        return first > DateTime.Now ? first : default;
                    }
                }
                """);

        string[] built = await repo.BuildAsync();
        string[] check = await repo.CheckAsync();
        await repo.SagaroInConsumerAsync("baseline", "--all", "PackConsumer.slnx");

        built.Where(d => d.StartsWith("Suppressed.cs", StringComparison.Ordinal)).ShouldHaveSingleItem().ShouldStartWith("Suppressed.cs(19,24) SR8900:");
        check.ShouldBe(built);
        (await repo.BuildAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_the_packs_own_project_When_testing_Then_every_rules_examples_run_also_those_shipped_off()
    {
        RulePackRepo repo = await fixture.RulePackRepoAsync();
        await repo.RestorePackSourceAsync();

        string output = await repo.SagaroAsync(repo.PackSource, "test");

        output.ShouldContain("All 4 rules pass their examples.");
        output.ShouldContain("PASS  SR8901");
    }

    [Fact]
    public async Task Given_a_restored_repo_When_listing_and_testing_Then_pack_rules_name_their_pack_and_their_examples_are_left_to_it()
    {
        RulePackRepo repo = await fixture.RulePackRepoAsync();
        await repo.BuildAsync();
        string version = (await fixture.RulePackAsync()).Version;

        string list = await repo.SagaroInConsumerAsync("list");
        string test = await repo.SagaroInConsumerAsync("test", "PackConsumer.slnx");

        list.ShouldContain("2 from rule packs");
        list.ShouldContain($"runs; projects that reference the pack; pack Contoso.Rules.Sample {version}: SR8900-no-datetime-now.yaml");
        list.ShouldContain($"switches on SR8901 (pack Contoso.Rules.Sample {version}: SR8901-no-console-writeline.yaml)");
        test.ShouldContain("Not run: the examples of Contoso.Rules.Sample");
        test.ShouldNotContain("SR8900");
    }

    [Fact]
    public async Task Given_the_packed_rule_pack_When_listing_its_entries_Then_it_holds_rules_and_props_and_no_assembly()
    {
        PackedPackage pack = await fixture.RulePackAsync();

        using ZipArchive archive = ZipFile.OpenRead(pack.Path);

        archive.Entries.Select(e => e.FullName).Where(n => n.Contains('/', StringComparison.Ordinal) && !n.StartsWith("package/", StringComparison.Ordinal) && !n.StartsWith("_rels/", StringComparison.Ordinal))
            .ShouldBe([
                "build/Contoso.Rules.Sample.props",
                "buildTransitive/Contoso.Rules.Sample.props",
                "sagaro/rules/SR8900-no-datetime-now.yaml",
                "sagaro/rules/SR8901-no-console-writeline.yaml",
                "sagaro/rules/SR8902-no-new-httpclient.yaml",
                "sagaro/rules/SR8903-no-gc-collect.yaml",
            ], ignoreOrder: true);
    }
}
