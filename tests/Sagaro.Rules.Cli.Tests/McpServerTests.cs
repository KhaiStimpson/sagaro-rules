using System.Text.Json.Nodes;
using Sagaro.Rules.Cli.Mcp;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary><c>sagaro-rules mcp</c>: MCP over the serve handlers, the create_rule gate, the settings switch and the hooks' pipe.</summary>
[Trait("Category", "Integration")]
public sealed class McpServerTests(SharedStoreShop shop) : IClassFixture<SharedStoreShop>
{
    private const string Bad = "System.Console.Beep();";
    private const string Good = "var x = 1;";

    [Fact]
    public async Task Given_a_client_When_it_initializes_and_lists_tools_Then_every_tool_from_the_brief_is_there()
    {
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);
        using McpServer server = new(tools, TextWriter.Null);

        JsonObject init = (await server.HandleAsync(Request(1, "initialize", new JsonObject { ["protocolVersion"] = "2025-06-18" }), Ct))!;
        JsonObject list = (await server.HandleAsync(Request(2, "tools/list"), Ct))!;
        JsonObject? notification = await server.HandleAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }, Ct);

        init["result"]!["protocolVersion"]!.GetValue<string>().ShouldBe("2025-06-18");
        init["result"]!["serverInfo"]!["name"]!.GetValue<string>().ShouldBe("sagaro-rules");
        list["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ShouldBe(
            ["check", "list_rules", "explain_rule", "preview_matches", "infer_rule", "validate_rule", "run_examples", "create_rule", "discover", "fix_all", "promote", "settings", "mine_reviews"]);
        notification.ShouldBeNull();
    }

    [Fact]
    public async Task Given_the_warm_workspace_When_tools_are_called_Then_they_answer_from_the_serve_handlers()
    {
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);

        JsonObject check = await CallAsync(tools, "check", new JsonObject { ["files"] = new JsonArray("src/Shop.Web/Logging.cs") });
        JsonObject list = await CallAsync(tools, "list_rules", []);
        JsonObject explain = await CallAsync(tools, "explain_rule", new JsonObject { ["id"] = "SR4002" });
        JsonObject infer = await CallAsync(tools, "infer_rule", new JsonObject { ["before"] = "string.IsNullOrWhiteSpace(name)", ["after"] = "name.IsBlank()" });

        Text(check).ShouldContain("\"ruleId\": \"SR4001\"");
        Text(check).ShouldContain("\"layer\": \"global\"");
        Text(list).ShouldContain("\"layer\": \"userProject\"");
        Text(explain).ShouldContain("\"layer\": \"userRepo\"");
        Text(explain).ShouldContain("sagaro-rules promote SR4002");
        Text(infer).ShouldContain("\"match\": \"string.IsNullOrWhiteSpace($name$)\"");
    }

    [Fact]
    public async Task Given_a_draft_When_creating_it_Then_it_needs_a_preview_and_passing_examples_and_goes_to_the_user_repo_store_layer()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        using StoreHome store = new();
        using McpTools tools = new(Env(repo.Root, store.Home), repo.Root);
        JsonObject failing = Draft(bad: Good, good: Good);
        JsonObject passing = Draft(bad: Bad, good: Good);

        JsonObject unpreviewed = await CallAsync(tools, "create_rule", new JsonObject { ["rule"] = passing.DeepClone() });
        JsonObject preview = await CallAsync(tools, "preview_matches", new JsonObject { ["rule"] = passing.DeepClone() });
        JsonObject bad = await CallAsync(tools, "create_rule", new JsonObject { ["rule"] = failing });
        JsonObject created = await CallAsync(tools, "create_rule", new JsonObject { ["rule"] = passing.DeepClone() });

        unpreviewed["isError"]!.GetValue<bool>().ShouldBeTrue();
        Text(unpreviewed).ShouldContain("Preview this draft with preview_matches first");
        preview["isError"]!.GetValue<bool>().ShouldBeFalse();
        bad["isError"]!.GetValue<bool>().ShouldBeTrue();
        Text(bad).ShouldContain("The rule's examples don't pass");
        created["isError"]!.GetValue<bool>().ShouldBeFalse(Text(created));
        Text(created).ShouldContain("\"id\": \"SR4000\"");
        Text(created).ShouldContain("\"layer\": \"userRepo\"");
        Text(created).ShouldContain("Offer to promote it");
        store.Exists("repos/github.com/contoso/shop/rules/SR4000-no-console-beep.yaml").ShouldBeTrue();
    }

    [Fact]
    public async Task Given_mcp_switched_off_When_tools_are_listed_or_called_Then_there_are_none()
    {
        using StoreHome store = new();
        store.Write("config.yaml", "claude:\n  mcp: off\n");
        using McpTools tools = new(Env(shop.Repo.Root, store.Home), shop.Repo.Root);

        tools.List().ShouldBeEmpty();
        using McpTools on = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);
        Text(await CallAsync(on, "settings", [])).ShouldContain("\"claude.fromReviews\": \"on\"");
        Text(await CallAsync(tools, "list_rules", [])).ShouldContain("switched off (claude.mcp: off)");
    }

    [Fact]
    public async Task Given_review_comments_When_mined_Then_repeated_suggestions_cluster_and_plain_comments_are_listed()
    {
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);
        string file = Path.Combine(AppContext.BaseDirectory, "Recorded", "github-review-comments.json");

        JsonObject mined = await CallAsync(tools, "mine_reviews", new JsonObject { ["file"] = file });
        JsonObject pasted = await CallAsync(tools, "mine_reviews", new JsonObject { ["text"] = "- Please use IClock, not DateTime.Now\n- /rule warn \"No DateTime.Now\"\n\nAnd don't new up HttpClient" });

        Text(mined).ShouldContain("\"clusters\"");
        Text(mined).ShouldContain("Suggested 4 times by 3 reviewers");
        Text(pasted).ShouldContain("\"body\": \"Please use IClock, not DateTime.Now\"");
        Text(pasted).ShouldContain("\"message\": \"No DateTime.Now\"");
    }

    [Fact]
    public async Task Given_a_running_server_When_a_hook_asks_over_the_pipe_Then_it_gets_the_check_from_the_warm_workspace()
    {
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);
        using CancellationTokenSource stop = new();
        string root = Sagaro.Rules.Cli.Store.RepoIdentity.Resolve(shop.Repo.Root).Root;
        Task serving = HookPipe.ServeAsync(HookPipe.NameFor(root), tools, TextWriter.Null, stop.Token);

        JsonObject? answer = await HookPipe.CheckAsync(root, new JsonObject { ["files"] = new JsonArray(shop.Repo.PathOf("src/Shop.Web/Logging.cs")) }, TimeSpan.FromMinutes(2), Ct);
        await stop.CancelAsync();
        await serving;

        answer!["ok"]!.GetValue<bool>().ShouldBeTrue(answer.ToJsonString());
        answer["report"]!["findings"]!.AsArray().Select(f => f!["ruleId"]!.GetValue<string>()).ShouldBe(["SR4001", "SR4002"]);
        (await HookPipe.CheckAsync(Path.Combine(root, "nowhere"), [], TimeSpan.FromSeconds(1), Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Given_a_server_still_loading_When_a_post_edit_check_asks_if_ready_Then_it_is_turned_away_at_once_and_answered_once_loaded()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        using StoreHome store = new();
        using McpTools tools = new(Env(repo.Root, store.Home), repo.Root);
        using CancellationTokenSource stop = new();
        string root = Sagaro.Rules.Cli.Store.RepoIdentity.Resolve(repo.Root).Root;
        Task serving = HookPipe.ServeAsync(HookPipe.NameFor(root), tools, TextWriter.Null, stop.Token);
        JsonObject request() => new() { ["files"] = new JsonArray(repo.PathOf("src/Shop.Web/Logging.cs")), ["ifReady"] = true };

        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        JsonObject? loading = await HookPipe.CheckAsync(root, request(), TimeSpan.FromMinutes(2), Ct);
        watch.Stop();
        await tools.Server.WorkspaceAsync(Ct);
        JsonObject? loaded = await HookPipe.CheckAsync(root, request(), TimeSpan.FromMinutes(2), Ct);
        await stop.CancelAsync();
        await serving;

        loading!["ok"]!.GetValue<bool>().ShouldBeFalse(loading.ToJsonString());
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        loaded!["ok"]!.GetValue<bool>().ShouldBeTrue(loaded.ToJsonString());
    }

    [Fact]
    public async Task Given_a_running_server_When_a_hook_asks_for_the_changes_since_a_ref_Then_it_answers()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        (await repo.GitAsync("update-ref", "refs/remotes/origin/main", "HEAD")).ExitCode.ShouldBe(0);
        repo.Write("src/Shop.Web/Added.cs", "namespace Shop.Web;\n\npublic static class Added\n{\n    public static System.DateTime When() => System.DateTime.Now;\n}\n");
        using StoreHome store = new();
        using McpTools tools = new(Env(repo.Root, store.Home), repo.Root);
        using CancellationTokenSource stop = new();
        string root = Sagaro.Rules.Cli.Store.RepoIdentity.Resolve(repo.Root).Root;
        Task serving = HookPipe.ServeAsync(HookPipe.NameFor(root), tools, TextWriter.Null, stop.Token);

        JsonObject? answer = await HookPipe.CheckAsync(root, new JsonObject { ["changedSince"] = "origin/main" }, TimeSpan.FromSeconds(60), Ct);
        await stop.CancelAsync();
        await serving;

        answer.ShouldNotBeNull();
        answer["report"]!["findings"]!.AsArray().Select(f => f!["ruleId"]!.GetValue<string>()).ShouldBe(["SR0002"]);
    }

    [Fact]
    public async Task Given_a_file_just_edited_on_disk_When_it_is_checked_Then_the_check_sees_the_edit_before_the_watcher_does()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        using StoreHome store = new();
        store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)");
        repo.Write("src/Shop.Web/Edited.cs", "namespace Shop.Web;\n\npublic static class Edited\n{\n    public static void Say() { }\n}\n");
        using McpTools tools = new(Env(repo.Root, store.Home), repo.Root);
        JsonObject args = new() { ["files"] = new JsonArray("src/Shop.Web/Edited.cs") };
        JsonObject before = await CallAsync(tools, "check", (JsonObject)args.DeepClone());

        repo.Write("src/Shop.Web/Edited.cs", "namespace Shop.Web;\n\npublic static class Edited\n{\n    public static void Say() => System.Console.WriteLine(1);\n}\n");
        JsonObject after = await CallAsync(tools, "check", (JsonObject)args.DeepClone());

        Text(before).ShouldContain("No rule violations.");
        Text(after).ShouldContain("\"ruleId\": \"SR4001\"");
    }

    [Fact]
    public async Task Given_bad_arguments_or_a_missing_file_When_a_tool_is_called_Then_it_answers_with_an_error_result_not_a_protocol_error()
    {
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);
        using McpServer server = new(tools, TextWriter.Null);

        JsonObject missing = (await server.HandleAsync(Request(1, "tools/call", new JsonObject { ["name"] = "mine_reviews", ["arguments"] = new JsonObject { ["file"] = "no-such-file.json" } }), Ct))!;
        JsonObject wrongType = (await server.HandleAsync(Request(2, "tools/call", new JsonObject { ["name"] = "explain_rule", ["arguments"] = new JsonObject { ["id"] = 2 } }), Ct))!;
        JsonObject badJson = (await server.HandleAsync(Request(3, "tools/call", new JsonObject { ["name"] = "validate_rule", ["arguments"] = new JsonObject { ["rule"] = new JsonObject { ["severity"] = new JsonArray() } } }), Ct))!;

        foreach (JsonObject response in new[] { missing, wrongType, badJson })
        {
            response["error"].ShouldBeNull(response.ToJsonString());
            response["result"]!["isError"]!.GetValue<bool>().ShouldBeTrue();
        }

        Text(missing["result"]!.AsObject()).ShouldContain("no-such-file.json");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CliEnvironment Env(string directory, string storeHome) => new(new StringWriter(), new StringWriter(), directory, storeHome: storeHome);

    private static JsonObject Request(int id, string method, JsonObject? parameters = null) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters ?? [] };

    private static async Task<JsonObject> CallAsync(McpTools tools, string name, JsonObject args) => (JsonObject)await tools.CallAsync(name, args, Ct);

    private static string Text(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private static JsonObject Draft(string bad, string good) => new()
    {
        ["title"] = "No Console.Beep",
        ["message"] = "Don't beep",
        ["match"] = "System.Console.Beep()",
        ["examples"] = new JsonObject { ["bad"] = bad, ["good"] = good },
    };
}
