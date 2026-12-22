using System.Text.Json;
using Newtonsoft.Json.Linq;
using Sagaro.Rules.Cli.Tests.Infrastructure;
using StreamJsonRpc;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>
/// Rule packs (docs/packs.md) in the hosts that show or write rules. The pack is laid out as NuGet installs it; that a real
/// package gets there, and that build and CLI agree, is tested in Sagaro.Rules.Package.Tests.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RulePackTests
{
    private const string Clock = "id: SR5001\ntitle: No clock\nmatch: \"System.DateTime.Now\"\n";
    private const string ConsoleOff = "id: SR5002\ntitle: No console\nenabled: false\nmatch: \"System.Console.WriteLine($x$)\"\n";
    private const string PackRules = "cache/contoso.rules/1.2.0/sagaro/rules/";

    [Fact]
    public async Task Given_a_pack_When_a_client_lists_reads_and_creates_rules_Then_pack_rules_are_named_and_edited_as_repo_overrides()
    {
        await using FixtureRepo repo = await ShopWithPackAsync();
        await using ServeClient serve = ServeClient.Start();
        JToken initialized = await serve.RequestAsync("initialize", new { workspace = repo.Root, clientName = "cli", protocolVersion = 2, watchFiles = false, warmUp = false });

        JToken[] rules = [.. (await serve.RequestAsync("listRules", new { }))["rules"]!];

        initialized["capabilities"]!["layers"]!.Values<string>().ShouldNotContain("pack"); // it lists where a rule can be created
        JToken clock = rules.Single(r => r["id"]!.Value<string>() == "SR5001");
        clock["layer"]!.Value<string>().ShouldBe("pack");
        clock["pack"]!.Value<string>().ShouldBe("Contoso.Rules");
        JToken console = rules.Single(r => r["id"]!.Value<string>() == "SR5002" && r["layer"]!.Value<string>() == "pack");
        console["enabled"]!.Value<bool>().ShouldBeTrue("the repo switches it on");
        rules.Single(r => r["id"]!.Value<string>() == "SR5002" && r["layer"]!.Value<string>() == "repo")["turnsOn"]!.Value<string>().ShouldBe(console["path"]!.Value<string>());

        rules.Single(r => r["id"]!.Value<string>() == "SR5003" && r["layer"]!.Value<string>() == "pack")["overriddenBy"]!.Values<string>()
            .ShouldHaveSingleItem()!.ShouldEndWith("SR5003-off.yaml");

        string clockPath = clock["path"]!.Value<string>()!;
        JToken read = await serve.RequestAsync("readRule", new { path = clockPath });
        read["layer"]!.Value<string>().ShouldBe("repo");
        read["draft"]!["title"] = "No clock here";
        JToken created = await serve.RequestAsync("createRule", new { draft = read["draft"], layer = "repo" });

        created["id"]!.Value<string>().ShouldBe("SR5001");
        created["path"]!.Value<string>()!.ShouldStartWith(repo.PathOf(".sagaro/rules"));
        (await File.ReadAllTextAsync(clockPath, TestContext.Current.CancellationToken)).ShouldBe(Clock);
    }

    [Theory]
    [InlineData("pack", null, "belong to its package")]
    [InlineData("repo", "SR5050", "no pack the loaded projects reference has it")]
    [InlineData("global", "SR5001", "your store ranks below packs")]
    public async Task Given_a_pack_When_creating_a_rule_that_could_not_work_Then_it_is_refused_with_the_reason(string layer, string? id, string reason)
    {
        await using FixtureRepo repo = await ShopWithPackAsync();
        using StoreHome store = new();
        await using ServeClient serve = ServeClient.StartWithStore(store.Home);
        await serve.RequestAsync("initialize", new { workspace = repo.Root, clientName = "cli", protocolVersion = 2, watchFiles = false, warmUp = false });

        RemoteInvocationException refused = await Should.ThrowAsync<RemoteInvocationException>(
            () => serve.RequestAsync("createRule", new { draft = new { id, match = "System.DateTime.Now" }, layer }));

        refused.Message.ShouldContain(reason);
    }

    [Fact]
    public async Task Given_projects_on_different_versions_of_a_pack_When_listing_Then_each_restored_version_is_named_and_unused_packs_are_left_out()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop", restore: false);
        repo.Write(PackRules + "SR5001-clock.yaml", Clock);
        repo.Write("cache/contoso.rules/1.10.0/sagaro/rules/SR5001-clock.yaml", Clock);
        repo.Write("cache/unused.rules/1.0.0/sagaro/rules/SR5101-x.yaml", Clock.Replace("SR5001", "SR5101", StringComparison.Ordinal));
        WriteAssets(repo, "src/Shop.Core/Shop.Core.csproj", ("Contoso.Rules", "1.2.0", "SR5001-clock.yaml", true));
        WriteAssets(repo, "src/Shop.Web/Shop.Web.csproj", ("Contoso.Rules", "1.10.0", "SR5001-clock.yaml", true), ("Unused.Rules", "1.0.0", "SR5101-x.yaml", false));

        CliResult text = await SagaroCli.RunAsync(repo.Root, "list");
        CliResult result = await SagaroCli.RunAsync(repo.Root, "list", "--format", "json");

        text.Output.ShouldContain("pack Contoso.Rules 1.2.0: SR5001-clock.yaml");
        text.Output.ShouldContain("pack Contoso.Rules 1.10.0: SR5001-clock.yaml");
        using JsonDocument json = JsonDocument.Parse(result.Output);
        JsonElement[] fromPacks = [.. json.RootElement.GetProperty("rules").EnumerateArray().Where(r => r.GetProperty("layer").GetString() == "pack")];
        fromPacks.Select(r => r.GetProperty("pack").GetString()).ShouldBe(["Contoso.Rules", "Contoso.Rules"]);
        fromPacks.ShouldAllBe(r => r.GetProperty("status").GetString() == "active");
    }

    /// <summary>The Shop fixture referencing a pack, wired as the two packages do it, with SR5002 (off in the pack) switched on and SR5003 switched off in the repo.</summary>
    private static async Task<FixtureRepo> ShopWithPackAsync()
    {
        FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        repo.Write(PackRules + "SR5001-clock.yaml", Clock);
        repo.Write(PackRules + "SR5002-console.yaml", ConsoleOff);
        repo.Write(PackRules + "SR5003-gc.yaml", "id: SR5003\ntitle: No GC.Collect\nmatch: \"System.GC.Collect()\"\n");
        repo.Write(".sagaro/rules/SR5002-on.yaml", "id: SR5002\nenabled: true\n");
        repo.Write(".sagaro/rules/SR5003-off.yaml", "id: SR5003\nenabled: false\n");
        repo.Write("Directory.Build.props", $"""
            <Project>
              <Import Project="{RepoFiles.PathOf("src/Sagaro.Rules.Package/buildTransitive/Sagaro.Rules.props")}" />
              <ItemGroup>
                <AdditionalFiles Include="$(MSBuildThisFileDirectory){PackRules}*.yaml" SagaroKind="rule" SagaroLayer="pack" SagaroPack="Contoso.Rules" />
              </ItemGroup>
            </Project>
            """);
        return repo;
    }

    /// <summary>The parts of <c>obj/project.assets.json</c> that say which packages a project uses.</summary>
    private static void WriteAssets(FixtureRepo repo, string project, params (string Id, string Version, string File, bool UsesBuildAssets)[] packs)
    {
        JObject libraries = [];
        JObject target = [];
        foreach ((string id, string version, string file, bool uses) in packs)
        {
            string key = $"{id}/{version}";
            libraries[key] = new JObject { ["type"] = "package", ["path"] = key.ToLowerInvariant(), ["files"] = new JArray($"buildTransitive/{id}.props", "sagaro/rules/" + file) };
            target[key] = new JObject { ["type"] = "package", ["build"] = new JObject { [uses ? $"buildTransitive/{id}.props" : "buildTransitive/_._"] = new JObject() } };
        }

        JObject assets = new()
        {
            ["version"] = 3,
            ["targets"] = new JObject { ["net10.0"] = target },
            ["libraries"] = libraries,
            ["packageFolders"] = new JObject { [repo.PathOf("cache")] = new JObject() },
            ["project"] = new JObject { ["restore"] = new JObject { ["projectPath"] = repo.PathOf(project) } },
        };
        repo.Write(Path.GetDirectoryName(project)!.Replace('\\', '/') + "/obj/project.assets.json", assets.ToString());
    }
}
