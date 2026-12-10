using System.Collections.Concurrent;
using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Editor;
using Sagaro.Rules.VisualStudio.Host.Server;

namespace Sagaro.Rules.VisualStudio.Tests.Infrastructure;

/// <summary>A started session against a <see cref="FakeServer"/>, a router, and a recording host and page.</summary>
internal sealed class BridgeHarness : IBridgeHost, IDisposable
{
    private BridgeHarness()
    {
        Session = new ServerSession(
            Launcher,
            dir => ServerLaunchResult.Found(new ServerLaunchSpec("dotnet.exe", ["sagaro-rules.dll", "serve"], dir, ServerSource.Bundled)),
            Listener);
        Router = new BridgeRouter(Session, this, json => Posted.Enqueue(JObject.Parse(json)));
    }

    public FakeLauncher Launcher { get; } = new();

    public RecordingListener Listener { get; } = new();

    public ServerSession Session { get; }

    public BridgeRouter Router { get; }

    public FakeServer Server => Launcher.Current;

    /// <summary>Messages posted to the page.</summary>
    public ConcurrentQueue<JObject> Posted { get; } = new();

    public ConcurrentQueue<(string Path, LspRange? Range)> Opened { get; } = new();

    public ConcurrentQueue<IReadOnlyList<string>> RulesCreated { get; } = new();

    public ConcurrentQueue<IReadOnlyList<string>> DismissalsCreated { get; } = new();

    public ConcurrentQueue<(string Message, string Kind)> Infos { get; } = new();

    public JToken? State { get; private set; }

    public int Restarts { get; private set; }

    public static async Task<BridgeHarness> StartAsync(string workspace = @"C:\repo\Shop.sln")
    {
        BridgeHarness harness = new();
        await harness.Session.StartAsync(workspace, TestContext.Current.CancellationToken);
        return harness;
    }

    /// <summary>Sends a UI request and waits for its response.</summary>
    public async Task<JObject> RequestAsync(int id, string method, JToken? parameters)
    {
        JObject message = new() { ["type"] = "request", ["id"] = id, ["method"] = method, ["params"] = parameters ?? JValue.CreateNull() };
        await Router.HandleMessageAsync(message.ToString());
        return ResponseFor(id);
    }

    public JObject ResponseFor(int id) =>
        Posted.Single(m => (string?)m["type"] == "response" && (int?)m["id"] == id);

    public Task SendAsync(JObject message) => Router.HandleMessageAsync(message.ToString());

    public JObject GetInitialState() => new() { ["view"] = Views.Discovery() };

    public Task RestartServerAsync()
    {
        Restarts++;
        return Task.CompletedTask;
    }

    public void OpenLocation(string path, LspRange? range) => Opened.Enqueue((path, range));

    public void ShowInfo(string message, string kind) => Infos.Enqueue((message, kind));

    public void SetState(JToken? state) => State = state;

    public void RuleCreated(IReadOnlyList<string> projectsToReload) => RulesCreated.Enqueue(projectsToReload);

    public void DismissalFileCreated(IReadOnlyList<string> projectsToReload) => DismissalsCreated.Enqueue(projectsToReload);

    public void Dispose() => Session.Dispose();
}
