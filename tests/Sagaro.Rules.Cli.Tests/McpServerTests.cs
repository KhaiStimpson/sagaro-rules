using System.Text;
using System.Text.Json.Nodes;
using Sagaro.Rules.Cli.Commands;
using Sagaro.Rules.Cli.Mcp;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary><c>sagaro-rules mcp</c>: MCP over the serve handlers, the create_rule gate, the settings switch and the hooks' pipe.</summary>
[Trait("Category", "Integration")]
public sealed class McpServerTests(SharedStoreShop shop) : IClassFixture<SharedStoreShop>
{
    private const string Bad = "System.Console.Beep();";
    private const string Good = "var x = 1;";
    private const string Validator = "src/Shop.Core/Customers/CustomerValidator.cs";

    [Fact]
    public async Task Given_a_client_on_stdio_When_it_initializes_lists_tools_and_calls_one_Then_each_request_is_answered_and_the_end_of_input_ends_the_server()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop", restore: false);
        using StoreHome store = new();
        using MemoryStream input = new(Encoding.UTF8.GetBytes(string.Join('\n',
            Request(1, "initialize", new JsonObject { ["protocolVersion"] = "2025-03-26" }).ToJsonString(),
            new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }.ToJsonString(),
            Request(2, "tools/list").ToJsonString(),
            Request(3, "tools/call", new JsonObject { ["name"] = "explain_rule", ["arguments"] = new JsonObject { ["id"] = "SR0002" } }).ToJsonString())));
        using MemoryStream output = new();
        CliEnvironment env = new(new StringWriter(), new StringWriter(), Path.GetTempPath(), protocolInput: input, protocolOutput: output, storeHome: store.Home);

        CliResult result = await SagaroCli.RunWithAsync(env, "mcp", "--workspace", repo.Root);

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldBeEmpty();
        // Requests are answered as they finish, in any order.
        Dictionary<int, JsonObject> answers = Lines(output).Select(l => JsonNode.Parse(l)!.AsObject()).ToDictionary(a => a["id"]!.GetValue<int>());
        answers.Keys.Order().ShouldBe([1, 2, 3]);
        answers[1]["result"]!["protocolVersion"]!.GetValue<string>().ShouldBe("2025-03-26");
        answers[1]["result"]!["serverInfo"]!["name"]!.GetValue<string>().ShouldBe("sagaro-rules");
        answers[2]["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ShouldBe(
            ["check", "list_rules", "explain_rule", "preview_matches", "infer_rule", "validate_rule", "run_examples", "create_rule", "discover", "fix_all", "promote", "settings", "mine_reviews"]);
        answers[3]["result"]!["isError"]!.GetValue<bool>().ShouldBeFalse();
        Text(answers[3]["result"]!.AsObject()).ShouldContain("\"id\": \"SR0002\"");
    }

    [Theory]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"nope"}""", """{"jsonrpc":"2.0","id":1,"error":{"code":-32601,"message":"Method not found: nope"}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":"a"}""", """{"jsonrpc":"2.0","id":"a","error":{"code":-32601,"message":"Method not found: "}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"nope"}}""", """{"jsonrpc":"2.0","id":1,"error":{"code":-32602,"message":"There's no tool 'nope'."}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,""", """{"jsonrpc":"2.0","id":null,"error":{"code":-32700,"message":"Parse error"}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"id":2,"method":"ping"}""", """{"jsonrpc":"2.0","id":null,"error":{"code":-32700,"message":"Parse error"}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":5}""", """{"jsonrpc":"2.0","id":1,"error":{"code":-32600,"message":"Invalid request"}}""")]
    [InlineData("""{"jsonrpc":"2.0","method":{}}""", """{"jsonrpc":"2.0","id":null,"error":{"code":-32600,"message":"Invalid request"}}""")]
    [InlineData("""[1]""", """{"jsonrpc":"2.0","id":null,"error":{"code":-32600,"message":"Invalid request"}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"ping"}""", """{"jsonrpc":"2.0","id":1,"result":{}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"resources/list"}""", """{"jsonrpc":"2.0","id":1,"result":{"resources":[]}}""")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"prompts/list"}""", """{"jsonrpc":"2.0","id":1,"result":{"prompts":[]}}""")]
    [InlineData("""{"jsonrpc":"2.0","method":"nope"}""")]
    [InlineData("  ")]
    public async Task Given_one_line_of_input_When_the_server_reads_it_Then_it_writes_the_answer_as_one_line_or_none_for_a_notification(string line, params string[] expected)
    {
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);
        using McpServer server = new(tools, TextWriter.Null);
        using MemoryStream input = new(Encoding.UTF8.GetBytes(line + "\n"));
        using MemoryStream output = new();

        await server.RunAsync(input, output, Ct);

        Lines(output).ShouldBe(expected);
    }

    [Fact]
    public async Task Given_a_line_that_isnt_json_When_a_request_follows_Then_it_is_still_answered()
    {
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);
        using McpServer server = new(tools, TextWriter.Null);
        using MemoryStream input = new("not json\n{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}\n"u8.ToArray());
        using MemoryStream output = new();

        await server.RunAsync(input, output, Ct);

        Lines(output).ShouldBe(
            ["""{"jsonrpc":"2.0","id":null,"error":{"code":-32700,"message":"Parse error"}}""", """{"jsonrpc":"2.0","id":2,"result":{}}"""],
            ignoreOrder: true);
    }

    [Fact]
    public async Task Given_an_unknown_protocol_version_When_initializing_Then_the_newest_one_is_offered()
    {
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);
        using McpServer server = new(tools, TextWriter.Null);

        JsonObject answer = (await server.HandleAsync(Request(1, "initialize", new JsonObject { ["protocolVersion"] = "1999-01-01" }), Ct))!;

        answer["result"]!["protocolVersion"]!.GetValue<string>().ShouldBe("2025-06-18");
    }

    [Theory]
    [InlineData("inconsistency", "inconsistency")]
    [InlineData("layerLeak")]
    public async Task Given_a_kind_When_discovering_Then_only_suggestions_of_that_kind_come_back_with_their_drafts(string asked, params string[] found)
    {
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);

        JsonObject result = await CallAsync(tools, "discover", new JsonObject { ["kinds"] = new JsonArray(asked) });

        result["isError"]!.GetValue<bool>().ShouldBeFalse(Text(result));
        JsonArray suggestions = JsonNode.Parse(Text(result))!["suggestions"]!.AsArray();
        suggestions.Select(s => s!["kind"]!.GetValue<string>()).ShouldBe(found);
        suggestions.ShouldAllBe(s => s!["draft"]!["match"]!.GetValue<string>().Length > 0);
    }

    [Fact]
    public async Task Given_replace_rule_violations_When_fix_all_runs_Then_it_shows_a_diff_by_default_and_writes_only_when_told_to()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        using StoreHome store = new();
        using McpTools tools = new(Env(repo.Root, store.Home), repo.Root);
        string before = repo.Read(Validator);

        JsonNode preview = JsonNode.Parse(Text(await CallAsync(tools, "fix_all", [])))!;
        string afterPreview = repo.Read(Validator);
        JsonNode otherRule = JsonNode.Parse(Text(await CallAsync(tools, "fix_all", new JsonObject { ["rule"] = "SR0002", ["dryRun"] = false })))!;
        JsonNode written = JsonNode.Parse(Text(await CallAsync(tools, "fix_all", new JsonObject { ["rule"] = "SR0001", ["dryRun"] = false })))!;

        preview["dryRun"]!.GetValue<bool>().ShouldBeTrue();
        preview["fixes"]!.GetValue<int>().ShouldBe(3);
        preview["files"]!.AsArray().Select(f => f!["path"]!.GetValue<string>()).ShouldBe([Validator, "src/Shop.Web/OrderClient.cs"], ignoreOrder: true);
        preview["files"]!.AsArray().Single(f => f!["path"]!.GetValue<string>() == Validator)!["diff"]!.GetValue<string>().ShouldContain("-        if (string.IsNullOrWhiteSpace(name))\n+        if (name.IsBlank())");
        afterPreview.ShouldBe(before);
        otherRule["fixes"]!.GetValue<int>().ShouldBe(0);
        otherRule["files"]!.AsArray().ShouldBeEmpty();
        written["dryRun"]!.GetValue<bool>().ShouldBeFalse();
        written["fixes"]!.GetValue<int>().ShouldBe(3);
        JsonNode file = written["files"]!.AsArray().Single(f => f!["path"]!.GetValue<string>() == Validator)!;
        file["byRule"]!["SR0001"]!.GetValue<int>().ShouldBe(2);
        file["diff"].ShouldBeNull();
        repo.Read(Validator).ShouldContain("if (name.IsBlank())");
        repo.Read(Validator).ShouldNotContain("IsNullOrWhiteSpace");
    }

    [Fact]
    public async Task Given_a_store_rule_When_promote_is_called_Then_a_pr_leaves_it_in_place_a_plain_call_moves_it_and_a_failure_is_an_error_result()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        using StoreHome store = new();
        string file = store.Rule($"repos/{StoreHome.ShopKey}/rules", "SR4001", "System.Console.Beep()", examplesBad: Bad, examplesGood: Good);
        FakePullRequests prs = new();
        using McpTools tools = new(new CliEnvironment(new StringWriter(), new StringWriter(), repo.Root, storeHome: store.Home) { PullRequests = prs }, repo.Root);

        JsonObject opened = await CallAsync(tools, "promote", new JsonObject { ["id"] = "SR4001", ["pr"] = true });
        bool keptByPr = File.Exists(file);
        JsonObject moved = await CallAsync(tools, "promote", new JsonObject { ["id"] = "SR4001", ["layer"] = "repo" });
        JsonObject gone = await CallAsync(tools, "promote", new JsonObject { ["id"] = "SR4001" });

        JsonNode.Parse(Text(opened))!["promoted"]!.GetValue<bool>().ShouldBeTrue();
        Text(opened).ShouldContain("Opened https://github.com/contoso/shop/pull/7: SR0004");
        prs.Opened.ShouldHaveSingleItem().RelativePath.ShouldBe(".sagaro/rules/SR0004-rule-sr4001.yaml");
        keptByPr.ShouldBeTrue();
        Text(moved).ShouldContain("Promoted SR4001 to SR0004 in .sagaro/rules/SR0004-rule-sr4001.yaml");
        repo.Exists(".sagaro/rules/SR0004-rule-sr4001.yaml").ShouldBeTrue();
        File.Exists(file).ShouldBeFalse();
        gone["isError"]!.GetValue<bool>().ShouldBeTrue();
        Text(gone).ShouldStartWith("Your store has no rule SR4001 for this repo.");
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
        await using HookPipeServer pipe = new(tools, shop.Repo.Root);

        JsonObject? answer = (await HookPipe.AskAsync(pipe.Root, new JsonObject { ["files"] = new JsonArray(shop.Repo.PathOf("src/Shop.Web/Logging.cs")) }, TimeSpan.FromMinutes(2), Ct)).Answer;

        answer!["ok"]!.GetValue<bool>().ShouldBeTrue(answer.ToJsonString());
        answer["report"]!["findings"]!.AsArray().Select(f => f!["ruleId"]!.GetValue<string>()).ShouldBe(["SR4001", "SR4002"]);
        (await HookPipe.AskAsync(Path.Combine(pipe.Root, "nowhere"), [], TimeSpan.FromSeconds(1), Ct)).Status.ShouldBe(PipeStatus.NoServer);
    }

    [Fact]
    public async Task Given_a_stopped_server_When_another_serves_the_same_repo_Then_the_new_one_gets_the_requests()
    {
        string root = Path.Combine(Path.GetTempPath(), "sagaro-pipe-" + Guid.NewGuid().ToString("N"));
        using McpTools tools = new(Env(shop.Repo.Root, shop.Store.Home), shop.Repo.Root);
        await new HookPipeServer(tools, root).DisposeAsync();
        await using HookPipeServer pipe = new(tools, root);

        PipeReply reply = await HookPipe.AskAsync(pipe.Root, new JsonObject { ["files"] = new JsonArray(1) }, TimeSpan.FromSeconds(10), Ct);

        reply.Status.ShouldBe(PipeStatus.Answered);
    }

    [Fact]
    public async Task Given_a_running_server_When_a_file_with_violations_is_edited_Then_the_post_edit_hook_lists_them_unless_switched_off()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        using StoreHome store = new();
        using McpTools tools = new(Env(repo.Root, store.Home), repo.Root);
        await using HookPipeServer pipe = new(tools, repo.Root);
        await tools.Session.WorkspaceAsync(Ct);
        JsonObject hook = new() { ["cwd"] = repo.Root, ["tool_name"] = "Edit", ["tool_input"] = new JsonObject { ["file_path"] = Validator } };

        JsonObject? byDefault = await HookCommand.RunAsync(Env(repo.Root, store.Home), "post-edit", hook, Ct);
        store.Write("config.yaml", "claude:\n  postEdit: off\n");
        JsonObject? off = await HookCommand.RunAsync(Env(repo.Root, store.Home), "post-edit", hook, Ct);

        byDefault!["hookSpecificOutput"]!["hookEventName"]!.GetValue<string>().ShouldBe("PostToolUse");
        string context = byDefault["hookSpecificOutput"]!["additionalContext"]!.GetValue<string>();
        context.ShouldStartWith("Sagaro Rules found 3 rule violations in CustomerValidator.cs after this edit:\n");
        context.ShouldContain($"- {Validator}(15,32): warning SR0002: ");
        off.ShouldBeNull();
    }

    [Fact]
    public async Task Given_a_server_still_loading_When_a_post_edit_check_asks_if_ready_Then_it_is_turned_away_at_once_and_answered_once_loaded()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        using StoreHome store = new();
        using McpTools tools = new(Env(repo.Root, store.Home), repo.Root);
        await using HookPipeServer pipe = new(tools, repo.Root);
        JsonObject request() => new() { ["files"] = new JsonArray(repo.PathOf("src/Shop.Web/Logging.cs")), ["ifReady"] = true };

        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        JsonObject? loading = (await HookPipe.AskAsync(pipe.Root, request(), TimeSpan.FromMinutes(2), Ct)).Answer;
        watch.Stop();
        await tools.Session.WorkspaceAsync(Ct);
        JsonObject? loaded = (await HookPipe.AskAsync(pipe.Root, request(), TimeSpan.FromMinutes(2), Ct)).Answer;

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
        await using HookPipeServer pipe = new(tools, repo.Root);

        JsonObject? answer = (await HookPipe.AskAsync(pipe.Root, new JsonObject { ["changedSince"] = "origin/main" }, TimeSpan.FromSeconds(60), Ct)).Answer;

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

    private static string[] Lines(MemoryStream output) => Encoding.UTF8.GetString(output.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static JsonObject Draft(string bad, string good) => new()
    {
        ["title"] = "No Console.Beep",
        ["message"] = "Don't beep",
        ["match"] = "System.Console.Beep()",
        ["examples"] = new JsonObject { ["bad"] = bad, ["good"] = good },
    };

    /// <summary>The hooks' pipe for a repo, as <c>sagaro-rules mcp</c> serves it, until disposed.</summary>
    private sealed class HookPipeServer : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _serving;

        public HookPipeServer(McpTools tools, string directory)
        {
            Root = RepoIdentity.Resolve(directory).Root;
            _serving = HookPipe.ServeAsync(HookPipe.NameFor(Root), tools, TextWriter.Null, _stop.Token);
        }

        public string Root { get; }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            await _serving;
            _stop.Dispose();
        }
    }
}
