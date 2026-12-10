using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Editor;
using Sagaro.Rules.VisualStudio.Host.Protocol;
using Sagaro.Rules.VisualStudio.Tests.Infrastructure;
using StreamJsonRpc;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class BridgeRouterTests
{
    [Fact]
    public async Task Given_a_server_request_When_the_UI_sends_it_Then_params_go_through_unchanged_and_the_result_comes_back()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        JObject parameters = JObject.Parse("""{ "pattern": "System.DateTime.Now", "maxResults": 200, "projects": ["Shop.Web"] }""");

        JObject response = await harness.RequestAsync(1, "previewMatches", parameters);

        response["result"]!["echo"]!.ShouldBe(parameters, JTokenComparer);
        harness.Server.Received.Last(r => r.Method == "previewMatches").Params.ShouldBe(parameters, JTokenComparer);
    }

    [Theory]
    [InlineData("previewMatches")]
    [InlineData("inferRule")]
    [InlineData("discover")]
    [InlineData("createRule")]
    [InlineData("listRules")]
    public async Task Given_each_forwarded_method_When_requested_Then_the_server_receives_that_method(string method)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        JObject response = await harness.RequestAsync(7, method, new JObject());

        response["error"].ShouldBeNull();
        harness.Server.Methods.ShouldContain(method);
    }

    [Fact]
    public async Task Given_the_server_fails_a_request_When_forwarded_Then_code_message_and_data_reach_the_UI()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["createRule"] = (_, _) => throw new LocalRpcException("The rule has problems.")
        {
            ErrorCode = -32001, // the server's "invalid draft" code
            ErrorData = new { errors = new[] { new { message = "Enter a pattern", field = "match" } } },
        };

        JObject response = await harness.RequestAsync(2, "createRule", JObject.Parse("""{ "draft": {}, "layer": "repo", "projectPath": null }"""));

        JToken error = response["error"]!;
        ((int)error["code"]!).ShouldBe(-32001);
        ((string?)error["message"]).ShouldBe("The rule has problems.");
        ((string?)error["data"]!["errors"]![0]!["field"]).ShouldBe("match");
        harness.RulesCreated.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_the_server_rejects_params_Then_the_invalid_params_code_and_message_reach_the_UI()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["discover"] = (_, _) => throw new LocalRpcException("That suggestion no longer applies.") { ErrorCode = -32602 };

        JObject response = await harness.RequestAsync(2, "discover", new JObject());

        ((int)response["error"]!["code"]!).ShouldBe(-32602);
        ((string?)response["error"]!["message"]).ShouldBe("That suggestion no longer applies.");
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
    [InlineData("initialize")]
    [InlineData("shutdown")]
    [InlineData("nonsense")]
    public async Task Given_a_method_the_UI_may_not_send_When_requested_Then_it_gets_method_not_found(string method)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        JObject response = await harness.RequestAsync(4, method, null);

        ((int)response["error"]!["code"]!).ShouldBe(BridgeException.MethodNotFound);
        harness.Server.Methods.Count(m => m == method).ShouldBe(method == "initialize" ? 1 : 0); // only the host's own initialize
    }

    [Fact]
    public async Task Given_createRule_succeeds_Then_the_host_is_told_which_projects_to_reload()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["createRule"] = (_, _) => Task.FromResult<JToken?>(JObject.Parse(
            """{ "id": "SR0004", "path": "C:\\repo\\.sagaro\\rules\\SR0004-x.yaml", "content": "id: SR0004", "projectsToReload": ["C:\\repo\\A\\A.csproj", "C:\\repo\\B\\B.csproj"] }"""));

        JObject response = await harness.RequestAsync(9, "createRule", JObject.Parse("""{ "draft": { "match": "x" }, "layer": "repo", "projectPath": null }"""));

        ((string?)response["result"]!["id"]).ShouldBe("SR0004");
        harness.RulesCreated.Single().ShouldBe([@"C:\repo\A\A.csproj", @"C:\repo\B\B.csproj"]);
    }

    [Fact]
    public async Task Given_dismissSuggestion_creates_dismissed_yaml_Then_the_host_is_told_which_projects_to_reload()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["dismissSuggestion"] = (_, _) => Task.FromResult<JToken?>(JObject.Parse(
            """{ "projectsToReload": ["C:\\repo\\A\\A.csproj", "C:\\repo\\B\\B.csproj"] }"""));

        await harness.RequestAsync(9, "dismissSuggestion", JObject.Parse("""{ "id": "S1" }"""));

        harness.DismissalsCreated.Single().ShouldBe([@"C:\repo\A\A.csproj", @"C:\repo\B\B.csproj"]);
    }

    [Theory]
    [InlineData("""{ "projectsToReload": [] }""")]
    [InlineData("null")]
    public async Task Given_dismissSuggestion_with_nothing_to_reload_or_an_older_server_Then_nothing_is_touched(string result)
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["dismissSuggestion"] = (_, _) => Task.FromResult<JToken?>(JToken.Parse(result));

        await harness.RequestAsync(9, "dismissSuggestion", JObject.Parse("""{ "id": "S1" }"""));

        harness.DismissalsCreated.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_dry_run_createRule_Then_nothing_is_touched()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["createRule"] = (_, _) => Task.FromResult<JToken?>(JObject.Parse(
            """{ "id": "SR0004", "path": "p", "content": "", "projectsToReload": ["C:\\repo\\A\\A.csproj"] }"""));

        await harness.RequestAsync(9, "createRule", JObject.Parse("""{ "draft": {}, "layer": "repo", "projectPath": null, "dryRun": true }"""));

        harness.RulesCreated.ShouldBeEmpty();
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

        (string path, Host.Editor.LspRange? range) = harness.Opened.Single();
        path.ShouldBe(@"C:\repo\A.cs");
        range.ShouldNotBeNull();
        range.Value.Start.Line.ShouldBe(3);
        range.Value.Start.Character.ShouldBe(4);
        range.Value.End.Character.ShouldBe(20);
    }

    [Fact]
    public async Task Given_a_store_layer_createRule_When_it_succeeds_Then_the_layer_reaches_the_server_and_every_project_is_reloaded()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        harness.Server.Handlers["createRule"] = (_, _) => Task.FromResult<JToken?>(JObject.Parse(
            """{ "id": "SR4001", "path": "C:\\Users\\dev\\.sagaro\\repos\\github.com\\o\\r\\rules\\SR4001-x.yaml", "content": "id: SR4001", "projectsToReload": ["C:\\repo\\A\\A.csproj", "C:\\repo\\B\\B.csproj"] }"""));

        JObject response = await harness.RequestAsync(9, "createRule", JObject.Parse("""{ "draft": { "match": "x" }, "layer": "userRepo", "projectPath": null }"""));

        ((string?)response["result"]!["id"]).ShouldBe("SR4001");
        ((string?)harness.Server.Received.Single(r => r.Method == "createRule").Params!["layer"]).ShouldBe("userRepo");
        harness.RulesCreated.Single().ShouldBe([@"C:\repo\A\A.csproj", @"C:\repo\B\B.csproj"]);
    }

    [Fact]
    public async Task Given_openLocation_for_a_store_rule_outside_the_solution_Then_the_host_opens_that_path()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        await harness.SendAsync(JObject.Parse(
            """{ "type": "notification", "method": "openLocation", "params": { "path": "C:/Users/dev/.sagaro/repos/github.com/o/r/rules/SR4001-x.yaml" } }"""));

        harness.Opened.Single().Path.ShouldBe("C:/Users/dev/.sagaro/repos/github.com/o/r/rules/SR4001-x.yaml");
        LocalPath.Normalize(harness.Opened.Single().Path).ShouldBe(@"C:\Users\dev\.sagaro\repos\github.com\o\r\rules\SR4001-x.yaml");
    }

    [Fact]
    public async Task Given_the_UI_is_ready_When_the_server_restarts_with_other_layers_Then_host_capabilities_reaches_the_UI()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();
        await harness.SendAsync(JObject.Parse("""{ "type": "notification", "method": "ready", "params": null }"""));
        InitializeResult v2 = new()
        {
            ProtocolVersion = 2,
            Capabilities = new ServerCapabilities { StoreLayers = true, Layers = ["global", "userRepo", "userProject", "repo", "project"] },
        };

        harness.Router.Notify("host/capabilities", HostCapabilities.ToJson(v2)).ShouldBeTrue();

        JObject posted = harness.Posted.Last();
        ((string?)posted["method"]).ShouldBe("host/capabilities");
        ((bool)posted["params"]!["storeLayers"]!).ShouldBeTrue();
    }

    [Fact]
    public async Task Given_openLocation_without_a_range_Then_the_host_just_opens_the_file()
    {
        using BridgeHarness harness = await BridgeHarness.StartAsync();

        await harness.SendAsync(JObject.Parse("""{ "type": "notification", "method": "openLocation", "params": { "path": "C:\\repo\\.sagaro\\rules\\SR0004.yaml" } }"""));

        harness.Opened.Single().Range.ShouldBeNull();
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

    private static readonly IEqualityComparer<JToken> JTokenComparer = new JTokenEqualityComparer();
}
