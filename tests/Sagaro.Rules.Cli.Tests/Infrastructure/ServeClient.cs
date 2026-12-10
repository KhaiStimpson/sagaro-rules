using System.Collections.Concurrent;
using Nerdbank.Streams;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Sagaro.Rules.Cli.Serve;
using StreamJsonRpc;

namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>
/// The server running in-process on a pipe, and a StreamJsonRpc client on the other end that speaks the protocol the
/// way the extensions do (LSP framing, camelCase JSON, one params object). Notifications are recorded by method.
/// </summary>
internal sealed class ServeClient : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, BlockingCollection<JToken>> _notifications = new(StringComparer.Ordinal);
    private readonly StringWriter _log = new();

    private ServeClient(Stream client, Stream server, string? storeHome = null)
    {
        Sagaro.Rules.Cli.Store.UserStore? store = storeHome is null ? null : new(storeHome);
        Server = Task.Run(() => SagaroServer.RunAsync(server, server, _log, store, CancellationToken.None));
        JsonMessageFormatter formatter = new();
        formatter.JsonSerializer.ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() };
        Rpc = new JsonRpc(new HeaderDelimitedMessageHandler(client, client, formatter));
        Rpc.AddLocalRpcTarget(new Sink(this));

        Rpc.StartListening();
    }

    public JsonRpc Rpc { get; }

    public Task<int> Server { get; }

    public string Log => _log.ToString();

    public static ServeClient Start()
    {
        (Stream client, Stream server) = FullDuplexStream.CreatePair();
        return Start(client, server);
    }

    /// <summary>The server on <paramref name="server"/>; the client talks on <paramref name="client"/> (which may already hold bytes).</summary>
    public static ServeClient Start(Stream client, Stream server) => new(client, server);

    /// <summary>A server that reads the user store at <paramref name="storeHome"/> (as <c>sagaro-rules serve</c> does by default).</summary>
    public static ServeClient StartWithStore(string storeHome)
    {
        (Stream client, Stream server) = FullDuplexStream.CreatePair();
        return new(client, server, storeHome);
    }

    public Task<JToken> RequestAsync(string method, object parameters) =>
        Rpc.InvokeWithParameterObjectAsync<JToken>(method, parameters, TestContext.Current.CancellationToken);

    /// <summary>The next notification of <paramref name="method"/> (waits up to two minutes).</summary>
    public JToken Next(string method) =>
        Queue(method).TryTake(out JToken? item, TimeSpan.FromMinutes(2)) ? item : throw new TimeoutException($"No {method} notification.\n{Log}");

    public async ValueTask DisposeAsync()
    {
        Rpc.Dispose();
        await Server.WaitAsync(TimeSpan.FromSeconds(30));
    }

    private BlockingCollection<JToken> Queue(string method) => _notifications.GetOrAdd(method, _ => []);

    private sealed class Sink(ServeClient client)
    {
        [JsonRpcMethod("sagaro/progress", UseSingleObjectParameterDeserialization = true)]
        public void Progress(JToken p) => client.Queue("sagaro/progress").Add(p);

        [JsonRpcMethod("sagaro/workspaceLoaded", UseSingleObjectParameterDeserialization = true)]
        public void WorkspaceLoaded(JToken p) => client.Queue("sagaro/workspaceLoaded").Add(p);

        [JsonRpcMethod("sagaro/solutionChanged", UseSingleObjectParameterDeserialization = true)]
        public void SolutionChanged(JToken p) => client.Queue("sagaro/solutionChanged").Add(p);

        [JsonRpcMethod("sagaro/rulesChanged", UseSingleObjectParameterDeserialization = true)]
        public void RulesChanged(JToken p) => client.Queue("sagaro/rulesChanged").Add(p);
    }
}
