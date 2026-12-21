using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Editor;
using Sagaro.Rules.VisualStudio.Host.Server;
using Sagaro.Rules.VisualStudio.Tests.Infrastructure;
using StreamJsonRpc;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class BridgeRouterTests
{
    [Theory]
    [InlineData("previewMatches")]
    [InlineData("inferRule")]
    [InlineData("discover")]
    [InlineData("createRule")]
    [InlineData("listRules")]
    public async Task Given_a_forwarded_method_When_the_UI_requests_it_Then_params_go_through_unchanged_and_the_result_comes_back(string method)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        JObject parameters = JObject.Parse("""{ "pattern": "System.DateTime.Now", "maxResults": 200, "projects": ["Shop.Web"] }""");

        JObject response = await harness.RequestAsync(7, method, parameters);

        response["error"].ShouldBeNull();
        response["result"]!["echo"]!.ShouldBe(parameters, JTokenComparer);
        harness.Server.Received.Single(r => r.Method == method).Params.ShouldBe(parameters, JTokenComparer);
    }

    [Theory]
    [InlineData("createRule", -32001, "The rule has problems.", """{ "errors": [{ "message": "Enter a pattern", "field": "match" }] }""")] // the server's "invalid draft" code
    [InlineData("discover", -32602, "That suggestion no longer applies.", null)]
    public async Task Given_the_server_fails_a_request_When_forwarded_Then_code_message_and_data_reach_the_UI(string method, int code, string message, string? data)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        JToken? errorData = data is null ? null : JToken.Parse(data);
        harness.Server.Handlers[method] = (_, _) => throw new LocalRpcException(message) { ErrorCode = code, ErrorData = errorData };

        JObject response = await harness.RequestAsync(2, method, JObject.Parse("""{ "draft": {}, "layer": "repo", "projectPath": null }"""));

        JToken error = response["error"]!;
        ((int)error["code"]!).ShouldBe(code);
        ((string?)error["message"]).ShouldBe(message);
        error["data"].ShouldBe(errorData, JTokenComparer);
        harness.ProjectsReloaded.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_pending_request_When_the_UI_cancels_it_Then_the_server_sees_the_cancellation_and_the_UI_gets_a_reply()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        Task request = harness.Router.HandleMessageAsync("""{ "type": "request", "id": 5, "method": "dismissSuggestion", "params": { "id": "S1" } }""");
        await Eventually.TrueAsync(() => harness.Server.Methods.Contains("dismissSuggestion"), "the request reaches the server");
        await harness.SendAsync(JObject.Parse("""{ "type": "cancel", "id": 5 }"""));
        await request;

        (await Task.WhenAny(harness.Server.CancellationObserved.Task, Task.Delay(5000, TestContext.Current.CancellationToken)))
            .ShouldBe(harness.Server.CancellationObserved.Task, "the server got $/cancelRequest");
        ((int)harness.ResponseFor(5)["error"]!["code"]!).ShouldBe(BridgeException.RequestCancelled);
    }

    // Reset cancels the pending requests one by one. Cancelling the first here finishes the second, so the router
    // reaches the second when its token source is already disposed: the race a cancel can lose to a reply.
    [Fact]
    public async Task Given_a_request_that_finishes_while_it_is_being_cancelled_When_the_page_resets_Then_its_result_still_arrives()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        HeldRequests server = new();
        BridgeRouter router = new(server, harness, json => harness.Posted.Enqueue(JObject.Parse(json)));
        Task first = router.HandleMessageAsync("""{ "type": "request", "id": 1, "method": "discover", "params": {} }""");
        Task second = router.HandleMessageAsync("""{ "type": "request", "id": 2, "method": "listRules", "params": {} }""");
        server.WhenCancelled("discover", () => server.Finish("listRules", "done"));

        Should.NotThrow(router.Reset);

        await Task.WhenAll(first, second);
        ((int)harness.ResponseFor(1)["error"]!["code"]!).ShouldBe(BridgeException.RequestCancelled);
        ((string?)harness.ResponseFor(2)["result"]).ShouldBe("done");
    }

    [Fact]
    public async Task Given_getInitialState_When_requested_Then_the_host_answers_without_the_server()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        JObject response = await harness.RequestAsync(1, "getInitialState", null);

        ((string?)response["result"]!["view"]!["view"]).ShouldBe("discovery");
        harness.Server.Methods.ShouldNotContain("getInitialState");
    }

    [Fact]
    public async Task Given_restartServer_When_requested_Then_the_host_restarts_and_replies_null()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        JObject response = await harness.RequestAsync(3, "restartServer", null);

        response["result"]!.Type.ShouldBe(JTokenType.Null);
        harness.Restarts.ShouldBe(1);
    }

    [Theory]
    [InlineData("initialize", 1)] // the host's own
    [InlineData("shutdown", 0)]
    [InlineData("nonsense", 0)]
    public async Task Given_a_method_the_UI_may_not_send_When_requested_Then_it_gets_method_not_found(string method, int received)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        JObject response = await harness.RequestAsync(4, method, null);

        ((int)response["error"]!["code"]!).ShouldBe(BridgeException.MethodNotFound);
        harness.Server.Methods.Count(m => m == method).ShouldBe(received);
    }

    [Theory]
    [InlineData("repo")]
    [InlineData("userRepo")]
    public async Task Given_a_layer_When_createRule_succeeds_Then_the_server_gets_the_layer_and_the_host_the_projects_to_reload(string layer)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["createRule"] = (_, _) => Task.FromResult<JToken?>(JObject.Parse(
            """{ "id": "SR0004", "path": "C:\\repo\\.sagaro\\rules\\SR0004-x.yaml", "content": "id: SR0004", "projectsToReload": ["C:\\repo\\A\\A.csproj", "C:\\repo\\B\\B.csproj"] }"""));

        JObject response = await harness.RequestAsync(9, "createRule", new JObject { ["draft"] = new JObject { ["match"] = "x" }, ["layer"] = layer, ["projectPath"] = null });

        ((string?)response["result"]!["id"]).ShouldBe("SR0004");
        ((string?)harness.Server.Received.Single(r => r.Method == "createRule").Params!["layer"]).ShouldBe(layer);
        harness.ProjectsReloaded.Single().ShouldBe([@"C:\repo\A\A.csproj", @"C:\repo\B\B.csproj"]);
    }

    [Fact]
    public async Task Given_dismissSuggestion_creates_dismissed_yaml_Then_the_host_is_told_which_projects_to_reload()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["dismissSuggestion"] = (_, _) => Task.FromResult<JToken?>(JObject.Parse(
            """{ "projectsToReload": ["C:\\repo\\A\\A.csproj", "C:\\repo\\B\\B.csproj"] }"""));

        await harness.RequestAsync(9, "dismissSuggestion", JObject.Parse("""{ "id": "S1" }"""));

        harness.ProjectsReloaded.Single().ShouldBe([@"C:\repo\A\A.csproj", @"C:\repo\B\B.csproj"]);
    }

    [Theory]
    [InlineData("""{ "projectsToReload": [] }""")]
    [InlineData("null")]
    public async Task Given_dismissSuggestion_with_nothing_to_reload_or_an_older_server_Then_nothing_is_touched(string result)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["dismissSuggestion"] = (_, _) => Task.FromResult<JToken?>(JToken.Parse(result));

        await harness.RequestAsync(9, "dismissSuggestion", JObject.Parse("""{ "id": "S1" }"""));

        harness.ProjectsReloaded.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_dry_run_createRule_Then_nothing_is_touched()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["createRule"] = (_, _) => Task.FromResult<JToken?>(JObject.Parse(
            """{ "id": "SR0004", "path": "p", "content": "", "projectsToReload": ["C:\\repo\\A\\A.csproj"] }"""));

        await harness.RequestAsync(9, "createRule", JObject.Parse("""{ "draft": {}, "layer": "repo", "projectPath": null, "dryRun": true }"""));

        harness.ProjectsReloaded.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_the_UI_is_not_ready_When_the_server_notifies_Then_nothing_is_posted_until_ready()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        harness.Router.Notify("sagaro/progress", new JObject { ["stage"] = "load" }).ShouldBeFalse();
        harness.Posted.ShouldBeEmpty();

        await harness.SendAsync(JObject.Parse("""{ "type": "notification", "method": "ready", "params": null }"""));
        harness.Router.Notify("sagaro/progress", new JObject { ["stage"] = "load" }).ShouldBeTrue();

        JObject posted = harness.Posted.Single();
        ((string?)posted["type"]).ShouldBe("notification");
        ((string?)posted["method"]).ShouldBe("sagaro/progress");
        ((string?)posted["params"]!["stage"]).ShouldBe("load");
    }

    [Fact]
    public async Task Given_the_page_reloads_When_reset_Then_notifications_wait_for_ready_again()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        await harness.SendAsync(JObject.Parse("""{ "type": "notification", "method": "ready", "params": null }"""));

        harness.Router.Reset();

        harness.Router.IsReady.ShouldBeFalse();
        harness.Router.Notify("host/themeChanged", new JObject { ["theme"] = "light" }).ShouldBeFalse();
    }

    [Fact]
    public async Task Given_openLocation_with_a_range_Then_the_host_gets_the_path_and_zero_based_range()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        await harness.SendAsync(JObject.Parse(
            """{ "type": "notification", "method": "openLocation", "params": { "path": "C:\\repo\\A.cs", "range": { "start": { "line": 3, "character": 4 }, "end": { "line": 3, "character": 20 } } } }"""));

        harness.Opened.Single().ShouldBe((@"C:\repo\A.cs", new LspRange(new LspPosition(3, 4), new LspPosition(3, 20))));
    }

    [Theory]
    [InlineData(@"C:\repo\.sagaro\rules\SR0004.yaml")]
    [InlineData("C:/Users/dev/.sagaro/repos/github.com/o/r/rules/SR4001-x.yaml")] // a store rule, outside the solution
    public async Task Given_openLocation_without_a_range_Then_the_host_just_opens_the_file(string path)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        await harness.SendAsync(new JObject { ["type"] = "notification", ["method"] = "openLocation", ["params"] = new JObject { ["path"] = path } });

        harness.Opened.Single().ShouldBe((path, null));
    }

    [Fact]
    public async Task Given_setState_and_showInfo_Then_the_host_keeps_the_state_and_shows_the_message()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        await harness.SendAsync(JObject.Parse("""{ "type": "notification", "method": "setState", "params": { "state": { "draft": { "id": "SR0001" } } } }"""));
        await harness.SendAsync(JObject.Parse("""{ "type": "notification", "method": "showInfo", "params": { "message": "Saved", "kind": "warning" } }"""));

        ((string?)harness.State!["draft"]!["id"]).ShouldBe("SR0001");
        harness.Infos.Single().ShouldBe(("Saved", "warning"));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("""{ "type": "request", "id": "x", "method": "discover" }""")]
    [InlineData("""{ "type": "mystery" }""")]
    public async Task Given_a_malformed_message_Then_it_is_ignored(string json)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        await harness.Router.HandleMessageAsync(json);

        harness.Posted.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_the_server_is_stopped_When_the_UI_requests_Then_it_gets_a_plain_not_running_error()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        await harness.Session.StopAsync();

        JObject response = await harness.RequestAsync(1, "discover", new JObject());

        ((int)response["error"]!["code"]!).ShouldBe(BridgeException.ServerNotRunning);
        ((string?)response["error"]!["message"]).ShouldNotBeNullOrWhiteSpace();
    }

    private static readonly IEqualityComparer<JToken?> JTokenComparer = new JTokenEqualityComparer()!;

    /// <summary>Requests that stay pending until the test finishes or cancels them, with continuations run inline.</summary>
    private sealed class HeldRequests : IServerRequests
    {
        private readonly Dictionary<string, (TaskCompletionSource<JToken?> Reply, CancellationToken Token)> _held = [];

        public Task<JToken?> RequestAsync(string method, JToken? parameters, CancellationToken cancellationToken)
        {
            _held[method] = (new TaskCompletionSource<JToken?>(), cancellationToken);
            return _held[method].Reply.Task;
        }

        public void Finish(string method, JToken result) => _held[method].Reply.SetResult(result);

        public void WhenCancelled(string method, Action onCancelled) => _held[method].Token.Register(() =>
        {
            onCancelled();
            _held[method].Reply.SetCanceled();
        });
    }
}
