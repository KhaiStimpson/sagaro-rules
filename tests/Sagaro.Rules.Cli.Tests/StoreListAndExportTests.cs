using System.Text.Json;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary><c>list</c>, <c>export</c> and <c>config</c> read the user store without loading the solution (docs/store.md).</summary>
[Trait("Category", "Integration")]
public sealed class StoreListAndExportTests(SharedStoreShop shop) : IClassFixture<SharedStoreShop>
{
    [Fact]
    public async Task Given_rules_at_every_layer_When_listing_Then_each_shows_its_layer_and_whether_it_runs()
    {
        CliResult result = await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "list");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("6 of 7 rules run (3 from your user store).");
        result.Output.ShouldContain("SR4001  global (store)        warning  Rule SR4001\n        runs; all projects; user store: global/rules/SR4001-rule.yaml");
        result.Output.ShouldContain("SR4002  user repo (store)");
        result.Output.ShouldContain("SR4003  user project (store)");
        result.Output.ShouldContain("runs; src/Shop.Core; user store: repos/github.com/contoso/shop/projects/src/Shop.Core/rules/SR4003-rule.yaml");
        result.Output.ShouldContain("SHADOWED by SR0002 (.sagaro/rules/SR0002-no-datetime-now.yaml)");
    }

    [Fact]
    public async Task Given_a_repo_rule_with_a_store_rules_id_When_listing_Then_it_warns_about_the_shadowing()
    {
        CliResult result = await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "list");

        result.Error.ShouldContain("Warning: SR0002 in .sagaro/rules/SR0002-no-datetime-now.yaml shadows your store rule user store: global/rules/SR0002-rule.yaml");
        result.Error.ShouldContain("Warning: user store: global/rules/SR0002-rule.yaml(1): SR0002 is a store rule with an id from the repo range.");
    }

    [Fact]
    public async Task Given_no_store_When_listing_Then_only_the_repos_rules_are_there()
    {
        CliResult withFlag = await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "list", "--no-store");
        CliResult without = await SagaroCli.RunAsync(shop.Repo.Root, "list");

        withFlag.Output.ShouldStartWith("3 of 3 rules run (0 from your user store, which is off).");
        without.Output.ShouldBe(withFlag.Output);
    }

    [Fact]
    public async Task Given_json_When_listing_Then_layers_and_statuses_are_machine_readable()
    {
        CliResult result = await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "list", "--format", "json");

        using JsonDocument json = JsonDocument.Parse(result.Output);
        json.RootElement.GetProperty("repoKey").GetString().ShouldBe("github.com/contoso/shop");
        Dictionary<string, string> layers = json.RootElement.GetProperty("rules").EnumerateArray()
            .Where(r => r.GetProperty("status").GetString() == "active")
            .ToDictionary(r => r.GetProperty("id").GetString()!, r => r.GetProperty("layer").GetString()!);
        layers.ShouldBe(new Dictionary<string, string>
        {
            ["SR0001"] = "repo",
            ["SR0002"] = "repo",
            ["SR0003"] = "project",
            ["SR4001"] = "global",
            ["SR4002"] = "userRepo",
            ["SR4003"] = "userProject",
        }, ignoreOrder: true);
        json.RootElement.GetProperty("warnings").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Given_the_store_When_exporting_for_claude_Then_every_active_rule_is_one_line_between_markers()
    {
        CliResult result = await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "export", "--format", "claude-md");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        string[] lines = result.Output.Split('\n');
        lines[0].ShouldStartWith("<!-- sagaro-rules:begin");
        result.Output.ShouldContain("6 active rules, 3 from the user's own store (~/.sagaro), which CI doesn't see.");
        result.Output.ShouldContain("- **SR4003** (warning, user project (store), only in src/Shop.Core): Store rule SR4003. Flags `System.DateTime.Today`");
        result.Output.ShouldContain("- **SR0001** (warning): Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace. Flags `string.IsNullOrWhiteSpace($value:string$)` -> write `$value$.IsBlank()`");
        result.Output.ShouldNotContain("Math.Abs");
        result.Output.TrimEnd().ShouldEndWith("<!-- sagaro-rules:end -->");
    }

    [Fact]
    public async Task Given_an_existing_claude_md_When_exporting_into_it_twice_Then_only_the_marked_block_changes()
    {
        string file = Path.Combine(Path.GetTempPath(), "sagaro-claude-" + Guid.NewGuid().ToString("N")[..8] + ".md");
        await File.WriteAllTextAsync(file, "# My notes\n\nKeep this.\n", TestContext.Current.CancellationToken);
        try
        {
            await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "export", "--format", "claude-md", "--output", file);
            CliResult second = await SagaroCli.RunWithStoreAsync(shop.Repo.Root, shop.Store.Home, "export", "--format", "claude-md", "--output", file);

            string text = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
            second.Output.ShouldContain("Wrote 6 rules to");
            text.ShouldStartWith("# My notes\n\nKeep this.\n\n<!-- sagaro-rules:begin");
            text.Split("sagaro-rules:begin").Length.ShouldBe(2);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
