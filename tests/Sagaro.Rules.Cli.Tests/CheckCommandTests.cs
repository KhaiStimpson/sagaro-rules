using System.Text.Json;
using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class CheckCommandTests(SharedStoreShop shop) : IClassFixture<SharedStoreShop>
{
    [Fact]
    public async Task Given_repo_and_store_rules_When_checking_the_solution_Then_findings_name_their_store_files_and_an_error_exits_1()
    {
        CliResult result = await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "check");

        result.ExitCode.ShouldBe(ExitCodes.Failed, result.ToString());
        result.Output.ShouldStartWith("8 rule violations in the solution. 1 is an error.");
        result.Output.ShouldContain("src/Shop.Web/Logging.cs(5,47): warning SR4001: Store rule SR4001 (SR4001, user store: global/rules/SR4001-rule.yaml) [user store]");
        result.Output.ShouldContain("src/Shop.Web/Logging.cs(7,39): warning SR4002: Store rule SR4002 (SR4002, user store: repos/github.com/contoso/shop/rules/SR4002-rule.yaml) [user store]");
        result.Output.ShouldContain("src/Shop.Web/OrderClient.cs(5,35): error SR0003:");
        result.Error.ShouldContain("Warning: SR0002 in .sagaro/rules/SR0002-no-datetime-now.yaml shadows your store rule SR0002-rule.yaml");
    }

    [Fact]
    public async Task Given_fail_on_none_When_checking_Then_it_reports_and_exits_0()
    {
        CliResult result = await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "check", "--fail-on", "none");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
    }

    [Fact]
    public async Task Given_files_When_checking_them_Then_only_their_findings_are_reported()
    {
        CliResult result = await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "check", "--files", "src/Shop.Web/Logging.cs", "--format", "json");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        using JsonDocument json = JsonDocument.Parse(result.Output);
        json.RootElement.GetProperty("files").GetInt32().ShouldBe(1);
        json.RootElement.GetProperty("findings").EnumerateArray().Select(f => (f.GetProperty("ruleId").GetString(), f.GetProperty("layer").GetString()))
            .ShouldBe([("SR4001", "global"), ("SR4002", "userRepo")]);
    }

    [Fact]
    public async Task Given_a_change_since_a_ref_When_checking_Then_only_findings_on_changed_lines_count()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        using StoreHome store = new();
        store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)");
        repo.Write("src/Shop.Web/OrderClient.cs", repo.Read("src/Shop.Web/OrderClient.cs") + "\npublic static class Added\n{\n    public static void Say() => System.Console.WriteLine(System.DateTime.Now);\n}\n");

        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "check", "--changed-since", "HEAD");
        CliResult whole = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "check", "--changed-since", "HEAD", "--whole-files", "--fail-on", "none");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("2 rule violations in the changes since HEAD.");
        result.Output.ShouldContain("warning SR4001:");
        result.Output.ShouldContain("warning SR0002:");
        result.Output.ShouldNotContain("SR0003");
        whole.Output.ShouldContain("error SR0003:");
    }

    [Fact]
    public async Task Given_an_unknown_ref_When_checking_changes_Then_it_is_a_usage_error() =>
        (await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "check", "--changed-since", "no-such-branch")).ExitCode.ShouldBe(ExitCodes.UsageError);

    [Fact]
    public async Task Given_a_store_baseline_When_checking_Then_baselined_findings_are_left_out()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        using StoreHome store = new();
        store.Rule("global/rules", "SR4001", "System.Net.Http.HttpClient");
        CliResult baselined = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "baseline", "SR4001");
        CliResult result = await SagaroCli.RunWithStoreAsync(repo.Root, store.Home, "check", "--files", "src/Shop.Web/OrderClient.cs", "--fail-on", "none");

        baselined.Output.ShouldContain("SR4001: baselined 2 violations in 1 file (user store: repos/github.com/contoso/shop/baseline/SR4001.json).");
        store.Exists("repos/github.com/contoso/shop/baseline/SR4001.json").ShouldBeTrue();
        repo.Exists(".sagaro/baseline/SR4001.json").ShouldBeFalse();
        result.Output.ShouldNotContain("SR4001:");
        result.Output.ShouldContain("(2 baselined, not shown.)");
    }

    [Fact]
    public void Given_a_unified_diff_When_parsed_Then_added_lines_are_known_per_file()
    {
        string diff = """
            diff --git a/src/A.cs b/src/A.cs
            --- a/src/A.cs
            +++ b/src/A.cs
            @@ -3,0 +4,2 @@ class A
            +line4
            +line5
            @@ -10 +12 @@
            -old
            +new
            diff --git a/gone.cs b/gone.cs
            +++ /dev/null
            """;
        string root = Path.GetTempPath();

        Dictionary<string, HashSet<int>?> parsed = ChangedLines.Parse(root, diff);

        parsed.Keys.ShouldHaveSingleItem().ShouldBe(Path.GetFullPath(Path.Combine(root, "src/A.cs")));
        parsed.Values.Single()!.Order().ShouldBe([4, 5, 12]);
    }

    [Fact]
    public async Task Given_a_changed_file_with_a_space_in_its_path_When_diffed_Then_it_counts_whatever_the_git_prefix_settings()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop", restore: false);
        repo.Write("src/Order Lines.cs", "class A { }\n");
        await repo.InitGitAsync();
        await repo.GitAsync("config", "diff.mnemonicPrefix", "true");
        repo.Write("src/Order Lines.cs", "class A { }\nclass B { }\n");

        (ChangedLines? changes, string? error) = await ChangedLines.SinceAsync(repo.Root, "HEAD", TestContext.Current.CancellationToken);

        error.ShouldBeNull();
        changes!.Contains(repo.PathOf("src/Order Lines.cs"), 2).ShouldBeTrue();
    }
}
