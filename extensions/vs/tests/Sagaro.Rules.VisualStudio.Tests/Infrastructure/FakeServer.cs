using System.Collections.Concurrent;
using Nerdbank.Streams;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Sagaro.Rules.VisualStudio.Host.Protocol;
using Sagaro.Rules.VisualStudio.Host.Server;
using StreamJsonRpc;

namespace Sagaro.Rules.VisualStudio.Tests.Infrastructure;

/// <summary>
/// An in-memory <c>sagaro-rules serve</c>: the server end of a duplex stream, speaking the same framing and formatter
/// as the real one. Records what it received; tests script answers per method.
/// </summary>
internal sealed class FakeServer : IServerProcess
{
    private readonly JsonRpc _rpc;
    private readonly TaskCompletionSource<int> _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FakeServer()
    {
        (Stream client, Stream server) = FullDuplexStream.CreatePair();
        Input = client;
        Output = client;
        JsonMessageFormatter formatter = new();
        formatter.JsonSerializer.ContractResolver = new CamelCasePropertyNamesContractResolver();
        _rpc = new JsonRpc(new HeaderDelimitedMessageHandler(server, server, formatter));
        _rpc.AddLocalRpcTarget(new Target(this), new JsonRpcTargetOptions { AllowNonPublicInvocation = true });
        _rpc.StartListening();
    }

    public Stream Input { get; }

    public Stream Output { get; }

    public Task<int> Exited => _exited.Task;

    /// <summary>Every request and notification received, in order: (method, params).</summary>
    public ConcurrentQueue<(string Method, JToken? Params)> Received { get; } = new();

    /// <summary>Answers for request methods; default echoes <c>{ echo: params }</c>.</summary>
    public Dictionary<string, Func<JToken?, CancellationToken, Task<JToken?>>> Handlers { get; } = [];

    public TaskCompletionSource<bool> CancellationObserved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when <c>initialize</c> may answer (tests hold it to observe the Starting state).</summary>
    public TaskCompletionSource<bool> AllowInitialize { get; set; } = CompletedSource();

    public bool Killed { get; private set; }

    /// <summary>What <c>initialize</c> answers: a protocol 1 server by default (no user store).</summary>
    public JObject InitializeAnswer { get; set; } = new()
    {
        ["protocolVersion"] = 1,
        ["serverVersion"] = "0.1.0-fake",
        ["msBuildVersion"] = "18.0",
        ["roslynVersion"] = "5.12",
        ["capabilities"] = new JObject { ["methods"] = new JArray("initialize", "shutdown", "previewMatches", "listRules", "listProjects") },
    };

    public Task NotifyAsync(string method, object parameters) => _rpc.NotifyWithParameterObjectAsync(method, parameters);

    /// <summary>The process "crashes".</summary>
    public void Crash(int exitCode = 134)
    {
        _rpc.Dispose();
        _exited.TrySetResult(exitCode);
    }

    public void Kill()
    {
        Killed = true;
        Crash(-1);
    }

    public void Dispose() => _rpc.Dispose();

    public IEnumerable<string> Methods => Received.Select(r => r.Method);

    private static TaskCompletionSource<bool> CompletedSource()
    {
        TaskCompletionSource<bool> source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult(true);
        return source;
    }

    private async Task<JToken?> HandleAsync(string method, JToken? parameters, CancellationToken cancellationToken)
    {
        Received.Enqueue((method, parameters));
        if (Handlers.TryGetValue(method, out Func<JToken?, CancellationToken, Task<JToken?>>? handler))
        {
            return await handler(parameters, cancellationToken);
        }

        return new JObject { ["echo"] = parameters?.DeepClone() };
    }

    /// <summary>The RPC surface; one params object per call, like the real server.</summary>
    private sealed class Target(FakeServer owner)
    {
        [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
        public async Task<JToken> InitializeAsync(JToken? parameters)
        {
            owner.Received.Enqueue(("initialize", parameters));
            await owner.AllowInitialize.Task;
            return owner.InitializeAnswer.DeepClone();
        }

        [JsonRpcMethod("shutdown")]
        public JToken? Shutdown()
        {
            owner.Received.Enqueue(("shutdown", null));
            return null;
        }

        [JsonRpcMethod("exit")]
        public void Exit()
        {
            owner.Received.Enqueue(("exit", null));
            owner._exited.TrySetResult(0);
        }

        [JsonRpcMethod("previewMatches", UseSingleObjectParameterDeserialization = true)]
        public Task<JToken?> PreviewMatchesAsync(JToken? parameters, CancellationToken cancellationToken) =>
            owner.HandleAsync("previewMatches", parameters, cancellationToken);

        [JsonRpcMethod("inferRule", UseSingleObjectParameterDeserialization = true)]
        public Task<JToken?> InferRuleAsync(JToken? parameters, CancellationToken cancellationToken) =>
            owner.HandleAsync("inferRule", parameters, cancellationToken);

        [JsonRpcMethod("discover", UseSingleObjectParameterDeserialization = true)]
        public Task<JToken?> DiscoverAsync(JToken? parameters, CancellationToken cancellationToken) =>
            owner.HandleAsync("discover", parameters, cancellationToken);

        [JsonRpcMethod("createRule", UseSingleObjectParameterDeserialization = true)]
        public Task<JToken?> CreateRuleAsync(JToken? parameters, CancellationToken cancellationToken) =>
            owner.HandleAsync("createRule", parameters, cancellationToken);

        [JsonRpcMethod("listRules", UseSingleObjectParameterDeserialization = true)]
        public Task<JToken?> ListRulesAsync(JToken? parameters, CancellationToken cancellationToken) =>
            owner.HandleAsync("listRules", parameters, cancellationToken);

        /// <summary>A handler's answer when the test set one; otherwise waits until cancelled (to test <c>$/cancelRequest</c>).</summary>
        [JsonRpcMethod("dismissSuggestion", UseSingleObjectParameterDeserialization = true)]
        public async Task<JToken?> DismissSuggestionAsync(JToken? parameters, CancellationToken cancellationToken)
        {
            if (owner.Handlers.ContainsKey("dismissSuggestion"))
            {
                return await owner.HandleAsync("dismissSuggestion", parameters, cancellationToken);
            }

            owner.Received.Enqueue(("dismissSuggestion", parameters));
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                owner.CancellationObserved.TrySetResult(true);
                throw;
            }

            return null;
        }
    }
}

/// <summary>Hands out <see cref="FakeServer"/>s and records launches.</summary>
internal sealed class FakeLauncher : IServerLauncher
{
    public List<ServerLaunchSpec> Launches { get; } = [];

    public List<FakeServer> Servers { get; } = [];

    public Action<FakeServer>? Configure { get; set; }

    public FakeServer Current => Servers[Servers.Count - 1];

    public IServerProcess Start(ServerLaunchSpec spec, Action<string> onStderrLine)
    {
        Launches.Add(spec);
        FakeServer server = new();
        Configure?.Invoke(server);
        Servers.Add(server);
        onStderrLine("fake server started");
        return server;
    }
}

/// <summary>Records what the session tells the IDE.</summary>
internal sealed class RecordingListener : IServerSessionListener
{
    public ConcurrentQueue<ServerSnapshot> Snapshots { get; } = new();

    public ConcurrentQueue<(string Method, JToken? Params)> Notifications { get; } = new();

    public ConcurrentQueue<string> Log { get; } = new();

    public ConcurrentQueue<string> Crashes { get; } = new();

    public void OnSnapshotChanged(ServerSnapshot snapshot, bool processLevel) => Snapshots.Enqueue(snapshot);

    public void OnNotification(string method, JToken? parameters) => Notifications.Enqueue((method, parameters));

    public ConcurrentQueue<InitializeResult> Initialized { get; } = new();

    public void OnInitialized(InitializeResult result) => Initialized.Enqueue(result);

    public void OnLog(string line) => Log.Enqueue(line);

    public void OnCrashed(string message) => Crashes.Enqueue(message);
}

internal static class Eventually
{
    /// <summary>Polls until <paramref name="condition"/> holds (5 s at most).</summary>
    public static async Task TrueAsync(Func<bool> condition, string because)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Timed out waiting: " + because);
            }

            await Task.Delay(10);
        }
    }
}
