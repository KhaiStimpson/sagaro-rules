using Newtonsoft.Json.Linq;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>Protocol 2 (docs/protocol.md): the user store's layers in listRules, createRule and readRule; v1 clients don't see them.</summary>
[Trait("Category", "Integration")]
public sealed class ServeStoreTests(SharedStoreShop shop) : IClassFixture<SharedStoreShop>
{
    [Fact]
    public async Task Given_a_v2_client_When_listing_rules_Then_store_rules_come_with_their_layers_and_shadowing()
    {
        await using ServeClient serve = ServeClient.StartWithStore(shop.Store.Home);
        JToken initialized = await InitializeAsync(serve, shop.Repo.Root, protocolVersion: 2);
        JToken loaded = serve.Next("sagaro/workspaceLoaded");

        JToken rules = await serve.RequestAsync("listRules", new { });

        initialized["protocolVersion"]!.Value<int>().ShouldBe(2);
        initialized["capabilities"]!["storeLayers"]!.Value<bool>().ShouldBeTrue();
        initialized["capabilities"]!["layers"]!.Values<string>().ShouldBe(["global", "userRepo", "userProject", "repo", "project"]);
        loaded["store"]!["repoKey"]!.Value<string>().ShouldBe("github.com/contoso/shop");
        Dictionary<string, string> layers = rules["rules"]!.ToDictionary(r => r["path"]!.Value<string>()!.Replace('\\', '/').Split('/')[^1], r => r["layer"]!.Value<string>()!);
        layers["SR4001-rule.yaml"].ShouldBe("global");
        layers["SR4002-rule.yaml"].ShouldBe("userRepo");
        layers["SR4003-rule.yaml"].ShouldBe("userProject");
        layers["SR0003-no-new-httpclient.yaml"].ShouldBe("project");
        rules["rules"]!.Single(r => r["path"]!.Value<string>()!.EndsWith("SR0002-rule.yaml", StringComparison.Ordinal))["shadowedBy"]!.Value<string>()!.ShouldEndWith("SR0002-no-datetime-now.yaml");
    }

    [Fact]
    public async Task Given_a_v1_client_When_listing_rules_Then_it_sees_only_repo_and_project_rules()
    {
        await using ServeClient serve = ServeClient.StartWithStore(shop.Store.Home);
        JToken initialized = await InitializeAsync(serve, shop.Repo.Root, protocolVersion: 1);

        JToken rules = await serve.RequestAsync("listRules", new { });

        initialized["protocolVersion"]!.Value<int>().ShouldBe(1);
        initialized["capabilities"]!["layers"]!.Values<string>().ShouldBe(["repo", "project"]);
        rules["rules"]!.Select(r => r["layer"]!.Value<string>()).Distinct().Order().ShouldBe(["project", "repo"]);
    }

    [Fact]
    public async Task Given_a_draft_and_a_store_layer_When_creating_Then_it_is_written_to_the_store_with_a_store_id_and_reads_back_with_its_layer()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        using StoreHome store = new();
        await using ServeClient serve = ServeClient.StartWithStore(store.Home);
        await InitializeAsync(serve, repo.Root, protocolVersion: 2);

        JToken created = await serve.RequestAsync("createRule", new
        {
            draft = new { title = "No Console.WriteLine", match = "System.Console.WriteLine($x$)" },
            layer = "userProject",
            projectPath = repo.PathOf("src/Shop.Web/Shop.Web.csproj"),
        });
        JToken read = await serve.RequestAsync("readRule", new { path = created["path"]!.Value<string>() });

        created["id"]!.Value<string>().ShouldBe("SR4000");
        created["path"]!.Value<string>()!.Replace('\\', '/').ShouldEndWith("repos/github.com/contoso/shop/projects/src/Shop.Web/rules/SR4000-no-console-writeline.yaml");
        read["layer"]!.Value<string>().ShouldBe("userProject");
        read["projectPath"]!.Value<string>()!.ShouldEndWith("Shop.Web.csproj");
    }

    [Fact]
    public async Task Given_a_v2_client_When_a_store_rule_changes_on_disk_Then_the_server_says_the_rules_changed()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop", restore: false);
        await repo.InitGitAsync();
        using StoreHome store = new();
        Directory.CreateDirectory(Path.Combine(store.Home, "global", "rules"));
        await using ServeClient serve = ServeClient.StartWithStore(store.Home);
        await InitializeAsync(serve, repo.Root, protocolVersion: 2);
        serve.Next("sagaro/workspaceLoaded");

        string file = store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)");

        List<string> paths = [];
        while (!paths.Contains(file, StringComparer.OrdinalIgnoreCase))
        {
            paths.AddRange(serve.Next("sagaro/rulesChanged")["paths"]!.Values<string>().OfType<string>());
        }

        paths.ShouldContain(file);
    }

    [Theory]
    [InlineData("$a$.ToLower() == $b$.ToLower()", 1)]
    [InlineData("!$s$.Any()", 1)]
    [InlineData("\"gift\"", 1)]
    [InlineData("if ($x$ == null) throw new System.ArgumentNullException(nameof($x$));", 1)]
    public async Task Given_an_operator_literal_or_statement_pattern_When_previewing_Then_the_text_prefilter_doesnt_hide_its_matches(string pattern, int expected)
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        repo.Write("src/Shop.Web/Pricing.cs", "using System.Linq;\n\nnamespace Shop.Web;\n\npublic static class Pricing\n{\n    public static bool Same(string a, string b) => a.ToLower() == b.ToLower();\n\n    public static bool Gift(string c) => c == \"gift\";\n\n    public static bool None(System.Collections.Generic.IEnumerable<int> s) => !s.Any();\n\n    public static void Need(object x)\n    {\n        if (x == null) throw new System.ArgumentNullException(nameof(x));\n    }\n}\n");
        await using ServeClient serve = ServeClient.Start();
        await InitializeAsync(serve, repo.Root, protocolVersion: 2);

        JToken preview = await serve.RequestAsync("previewMatches", new { pattern });

        preview["errors"]!.Count().ShouldBe(0, preview.ToString());
        preview["totalMatches"]!.Value<int>().ShouldBeGreaterThanOrEqualTo(expected, preview.ToString());
    }

    private static async Task<JToken> InitializeAsync(ServeClient serve, string root, int protocolVersion) =>
        await serve.RequestAsync("initialize", new { workspace = root, clientName = "cli", protocolVersion, watchFiles = false, warmUp = false });
}
