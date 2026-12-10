using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Protocol;
using Sagaro.Rules.VisualStudio.Host.Server;
using Sagaro.Rules.VisualStudio.Tests.Infrastructure;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class ServerSessionTests
{
    private readonly FakeLauncher _launcher = new();
    private readonly RecordingListener _listener = new();

    private ServerSession NewSession(Func<string, ServerLaunchResult>? resolve = null) => new(
        _launcher,
        resolve ?? (dir => ServerLaunchResult.Found(new ServerLaunchSpec("dotnet.exe", ["server\\sagaro-rules.dll", "serve"], dir, ServerSource.Bundled))),
        _listener);

    [Fact]
    public async Task Given_a_solution_When_started_Then_initialize_carries_the_vs_client_settings()
    {
        using ServerSession session = NewSession();

        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);

        JToken parameters = _launcher.Current.Received.First(r => r.Method == "initialize").Params!;
        ((string?)parameters["workspace"]).ShouldBe(@"C:\repo\Shop.sln");
        ((string?)parameters["clientName"]).ShouldBe("vs");
        ((int)parameters["protocolVersion"]!).ShouldBe(2);
        ((bool)parameters["watchFiles"]!).ShouldBeTrue();
        _launcher.Launches.Single().WorkingDirectory.ShouldBe(@"C:\repo");
    }

    [Fact]
    public async Task Given_a_started_server_Then_status_goes_starting_loading_then_ready_on_workspaceLoaded()
    {
        using ServerSession session = NewSession();
        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);
        session.Snapshot.Status.ShouldBe(ServerStatus.Loading);

        await _launcher.Current.NotifyAsync("sagaro/progress", new { stage = "load", message = "Loading projects", done = 1, total = 3 });
        await Eventually.TrueAsync(() => session.Snapshot.Progress is not null, "progress arrives");
        session.Snapshot.ToStatusText().ShouldBe("Sagaro Rules: Loading projects (1/3)");

        await _launcher.Current.NotifyAsync("sagaro/workspaceLoaded", new { workspace = "x", projectCount = 3, documentCount = 40, loadMs = 900, diagnostics = Array.Empty<object>() });
        await Eventually.TrueAsync(() => session.Snapshot.Status == ServerStatus.Ready, "the workspace loads");

        _listener.Snapshots.Select(s => s.Status).Distinct().ShouldBe([ServerStatus.Starting, ServerStatus.Loading, ServerStatus.Ready]);
        _listener.Notifications.Select(n => n.Method).ShouldBe(["sagaro/progress", "sagaro/workspaceLoaded"]);
        session.Snapshot.ToStatusText().ShouldBe("Sagaro Rules: ready (3 projects)");
    }

    [Fact]
    public async Task Given_the_load_reports_an_error_Then_status_is_failed_with_that_message()
    {
        using ServerSession session = NewSession();
        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);

        await _launcher.Current.NotifyAsync("sagaro/workspaceLoaded", new { workspace = "x", projectCount = 0, documentCount = 0, loadMs = 1, diagnostics = Array.Empty<object>(), error = "MSBuild couldn't load Shop.sln" });
        await Eventually.TrueAsync(() => session.Snapshot.Status == ServerStatus.Failed, "the load fails");

        session.Snapshot.Message.ShouldBe("MSBuild couldn't load Shop.sln");
        session.Snapshot.ToJson()["workspaceLoaded"]!["error"]!.ToString().ShouldBe("MSBuild couldn't load Shop.sln");
    }

    [Fact]
    public async Task Given_a_request_while_initialize_is_pending_Then_it_waits_and_then_goes_through()
    {
        _launcher.Configure = server => server.AllowInitialize = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using ServerSession session = NewSession();

        Task start = session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);
        await Eventually.TrueAsync(() => _launcher.Servers.Count == 1, "the process launches");
        session.Snapshot.Status.ShouldBe(ServerStatus.Starting);
        Task<JToken?> request = session.RequestAsync("discover", new JObject(), TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        request.IsCompleted.ShouldBeFalse();
        _launcher.Current.Methods.ShouldNotContain("discover");

        _launcher.Current.AllowInitialize.SetResult(true);
        await start;
        JToken? result = await request;

        result!["echo"].ShouldNotBeNull();
    }

    [Fact]
    public async Task Given_a_running_server_When_stopped_Then_it_gets_shutdown_then_exit_and_status_is_stopped()
    {
        using ServerSession session = NewSession();
        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);
        FakeServer server = _launcher.Current;

        await session.StopAsync();

        server.Methods.ShouldBe(["initialize", "shutdown", "exit"]);
        session.Snapshot.Status.ShouldBe(ServerStatus.Stopped);
        session.IsRunning.ShouldBeFalse();
        _listener.Crashes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_the_process_dies_Then_status_is_failed_and_a_crash_is_reported_once()
    {
        using ServerSession session = NewSession();
        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);

        _launcher.Current.Crash(134);
        await Eventually.TrueAsync(() => !_listener.Crashes.IsEmpty, "the crash is reported");

        session.Snapshot.Status.ShouldBe(ServerStatus.Failed);
        session.Snapshot.Message.ShouldNotBeNull().ShouldContain("exit code 134");
        _listener.Crashes.Count.ShouldBe(1);
        BridgeException error = await Should.ThrowAsync<BridgeException>(
            () => session.RequestAsync("discover", new JObject(), TestContext.Current.CancellationToken));
        error.Code.ShouldBe(BridgeException.ServerNotRunning);
    }

    [Fact]
    public async Task Given_a_crash_When_restarted_Then_a_new_process_starts_for_the_same_workspace()
    {
        using ServerSession session = NewSession();
        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);
        _launcher.Current.Crash();
        await Eventually.TrueAsync(() => session.Snapshot.Status == ServerStatus.Failed, "the crash is seen");

        await session.RestartAsync(TestContext.Current.CancellationToken);

        _launcher.Servers.Count.ShouldBe(2);
        ((string?)_launcher.Current.Received.First().Params!["workspace"]).ShouldBe(@"C:\repo\Shop.sln");
        session.Snapshot.Status.ShouldBe(ServerStatus.Loading);
        (await session.RequestAsync("listRules", new JObject(), TestContext.Current.CancellationToken)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Given_a_restart_Then_the_old_process_is_shut_down_and_its_exit_is_not_a_crash()
    {
        using ServerSession session = NewSession();
        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);
        FakeServer first = _launcher.Current;

        await session.RestartAsync(TestContext.Current.CancellationToken);

        first.Methods.ShouldContain("shutdown");
        (await first.Exited).ShouldBe(0);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        _listener.Crashes.ShouldBeEmpty();
        session.Snapshot.Status.ShouldBe(ServerStatus.Loading);
    }

    [Fact]
    public async Task Given_no_server_can_be_found_Then_status_is_failed_with_the_reason_and_nothing_launches()
    {
        using ServerSession session = NewSession(_ => ServerLaunchResult.NotFound("The Sagaro Rules server wasn't found."));

        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);

        _launcher.Launches.ShouldBeEmpty();
        session.Snapshot.Status.ShouldBe(ServerStatus.Failed);
        session.Snapshot.Message.ShouldBe("The Sagaro Rules server wasn't found.");
        _listener.Crashes.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_stderr_output_Then_it_goes_to_the_log()
    {
        using ServerSession session = NewSession();

        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);

        _listener.Log.ShouldContain("fake server started");
        _listener.Log.ShouldContain(l => l.Contains("0.1.0-fake"));
    }

    [Fact]
    public async Task Given_an_initialized_server_Then_its_capabilities_are_known_until_it_stops()
    {
        using ServerSession session = NewSession();
        session.Supports("listProjects").ShouldBeFalse();

        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);

        session.ServerInfo!.ServerVersion.ShouldBe("0.1.0-fake");
        session.Supports("listProjects").ShouldBeTrue();
        session.Supports("generalizeSelection").ShouldBeFalse();
        await session.StopAsync();
        session.ServerInfo.ShouldBeNull();
    }

    [Fact]
    public async Task Given_a_v2_server_with_the_store_When_it_initializes_Then_the_listener_hears_its_layers()
    {
        _launcher.Configure = server =>
        {
            server.InitializeAnswer["protocolVersion"] = 2;
            server.InitializeAnswer["capabilities"]!["storeLayers"] = true;
            server.InitializeAnswer["capabilities"]!["layers"] = new JArray("global", "userRepo", "userProject", "repo", "project");
        };
        using ServerSession session = NewSession();

        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);

        InitializeResult result = _listener.Initialized.Single();
        result.Capabilities.StoreLayers.ShouldBeTrue();
        HostCapabilities.LayersOf(result).ShouldBe(["global", "userRepo", "userProject", "repo", "project"]);
        _listener.Log.ShouldNotContain(l => l.Contains("no user store"));
    }

    [Fact]
    public async Task Given_a_v1_server_When_it_initializes_Then_it_is_logged_and_only_repo_and_project_are_offered()
    {
        using ServerSession session = NewSession();

        await session.StartAsync(@"C:\repo\Shop.sln", TestContext.Current.CancellationToken);

        HostCapabilities.LayersOf(_listener.Initialized.Single()).ShouldBe(["repo", "project"]);
        _listener.Log.ShouldContain("The server speaks protocol 1, so rules go in the repo or a project only (no user store).");
    }

    [Fact]
    public void WorkingDirectoryFor_a_solution_file_is_its_folder() =>
        ServerSession.WorkingDirectoryFor(@"C:\repo\src\Shop.sln").ShouldBe(@"C:\repo\src");
}
