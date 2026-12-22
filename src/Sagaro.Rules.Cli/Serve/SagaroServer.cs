using Microsoft.CodeAnalysis;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Core.Authoring;
using StreamJsonRpc;

namespace Sagaro.Rules.Cli.Serve;

/// <summary>
/// <c>sagaro-rules serve</c>: the protocol in docs/protocol.md over JSON-RPC 2.0 with LSP <c>Content-Length</c> framing.
/// <c>initialize</c> answers at once and the workspace loads in the background (<see cref="WorkspaceSession"/>); every other
/// request waits for it. The server exits on <c>exit</c> or when its input closes.
/// </summary>
internal sealed class SagaroServer : IDisposable
{
    /// <summary>2 adds the user store's layers (docs/protocol.md, "Version 2"); a v1 client still gets v1 behaviour.</summary>
    public const int ProtocolVersion = 2;

    private static readonly string[] Methods =
        ["initialize", "shutdown", "previewMatches", "inferRule", "generalizeSelection", "discover", "dismissSuggestion", "createRule", "listRules", "listProjects", "readRule", "runExamples", "validateRule"];

    private static readonly string[] Notifications =
        ["exit", "sagaro/progress", "sagaro/workspaceLoaded", "sagaro/solutionChanged", "sagaro/rulesChanged", "sagaro/didChange", "sagaro/didChangeWatchedFiles"];

    private readonly JsonRpc _rpc;
    private readonly ServerLog _log;
    private readonly WorkspaceSession _session;
    private readonly RuleWorkbench _workbench;
    private readonly RuleDrafter _drafter;
    private readonly TaskCompletionSource _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private SagaroServer(Stream input, Stream output, ServerLog log, UserStore? store)
    {
        _log = log;
        _session = new WorkspaceSession(log, store, Notify);
        _workbench = new RuleWorkbench(_session);
        _drafter = new RuleDrafter(_session);
        JsonMessageFormatter formatter = new();
        formatter.JsonSerializer.ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false } };
        formatter.JsonSerializer.NullValueHandling = NullValueHandling.Ignore;
        _rpc = new JsonRpc(new HeaderDelimitedMessageHandler(output, input, formatter));
        _rpc.AddLocalRpcTarget(this, new JsonRpcTargetOptions { DisposeOnDisconnect = false });
    }

    /// <summary>Serves until <c>exit</c> or until <paramref name="input"/> ends, with <paramref name="store"/>'s rules (null: repo rules only).</summary>
    public static async Task<int> RunAsync(Stream input, Stream output, TextWriter log, UserStore? store, CancellationToken cancellationToken)
    {
        using SagaroServer server = new(new Utf8BomSkippingStream(input), output, new ServerLog(log), store);
        server._log.Info($"sagaro-rules serve {ToolVersion.Current} (protocol {ProtocolVersion})");
        server._rpc.StartListening();
        using CancellationTokenRegistration registration = cancellationToken.Register(() => server._exit.TrySetResult());
        await Task.WhenAny(server._rpc.Completion, server._exit.Task);
        server._log.Info("exiting");
        return ExitCodes.Ok;
    }

    public void Dispose()
    {
        _rpc.Dispose();
        _session.Dispose();
    }

    [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
    public InitializeResult Initialize(InitializeParams parameters)
    {
        _session.Start(parameters);
        bool store = _session.SeesStore;
        return new InitializeResult
        {
            ProtocolVersion = Math.Clamp(parameters.ProtocolVersion, 1, ProtocolVersion),
            ServerVersion = ToolVersion.Current,
            MsBuildVersion = MSBuildSetup.Version,
            RoslynVersion = ToolVersion.Of(typeof(Compilation).Assembly) ?? "",
            Capabilities = new ServerCapabilities
            {
                Methods = [.. Methods],
                Notifications = [.. Notifications],
                StoreLayers = store,
                Layers = [.. (store ? RuleLayers.Writable : [RuleLayer.Repo, RuleLayer.Project]).Select(RuleLayers.ToName)],
            },
        };
    }

    [JsonRpcMethod("shutdown")]
    public object? Shutdown()
    {
        _log.Info("shutdown");
        _session.StopWatching();
        return null;
    }

    [JsonRpcMethod("exit")]
    public void Exit() => _exit.TrySetResult();

    [JsonRpcMethod("sagaro/didChange", UseSingleObjectParameterDeserialization = true)]
    public void DidChange(DidChangeParams parameters) => _session.SetBuffer(parameters.Path, parameters.Text);

    [JsonRpcMethod("sagaro/didChangeWatchedFiles", UseSingleObjectParameterDeserialization = true)]
    public void DidChangeWatchedFiles(DidChangeWatchedFilesParams parameters) =>
        _session.OnFilesChanged([.. parameters.Changes.Select(c => (c.Path, NormalizeType(c.Type)))]);

    [JsonRpcMethod("previewMatches", UseSingleObjectParameterDeserialization = true)]
    public Task<PreviewMatchesResult> PreviewMatchesAsync(PreviewMatchesParams parameters, CancellationToken cancellationToken) => _workbench.PreviewMatchesAsync(parameters, cancellationToken);

    [JsonRpcMethod("inferRule", UseSingleObjectParameterDeserialization = true)]
    public Task<InferRuleResult> InferRuleAsync(InferRuleParams parameters, CancellationToken cancellationToken) => _drafter.InferRuleAsync(parameters, cancellationToken);

    [JsonRpcMethod("generalizeSelection", UseSingleObjectParameterDeserialization = true)]
    public Task<GeneralizeSelectionResult> GeneralizeSelectionAsync(GeneralizeSelectionParams parameters, CancellationToken cancellationToken) => _drafter.GeneralizeSelectionAsync(parameters, cancellationToken);

    [JsonRpcMethod("discover", UseSingleObjectParameterDeserialization = true)]
    public Task<DiscoverResult> DiscoverAsync(DiscoverParams? parameters, CancellationToken cancellationToken) => _workbench.DiscoverAsync(parameters, cancellationToken);

    [JsonRpcMethod("dismissSuggestion", UseSingleObjectParameterDeserialization = true)]
    public Task<DismissSuggestionResult> DismissSuggestionAsync(DismissSuggestionParams parameters, CancellationToken cancellationToken) => _workbench.DismissSuggestionAsync(parameters, cancellationToken);

    [JsonRpcMethod("createRule", UseSingleObjectParameterDeserialization = true)]
    public Task<CreateRuleResult> CreateRuleAsync(CreateRuleParams parameters, CancellationToken cancellationToken) => _workbench.CreateRuleAsync(parameters, cancellationToken);

    /// <summary>Takes no parameters; what a client sends anyway is ignored.</summary>
    [JsonRpcMethod("listRules", UseSingleObjectParameterDeserialization = true)]
    public Task<ListRulesResult> ListRulesAsync(object? parameters = null, CancellationToken cancellationToken = default) => _workbench.ListRulesAsync(cancellationToken);

    /// <summary>Takes no parameters; what a client sends anyway is ignored.</summary>
    [JsonRpcMethod("listProjects", UseSingleObjectParameterDeserialization = true)]
    public Task<ListProjectsResult> ListProjectsAsync(object? parameters = null, CancellationToken cancellationToken = default) => _workbench.ListProjectsAsync(cancellationToken);

    [JsonRpcMethod("readRule", UseSingleObjectParameterDeserialization = true)]
    public Task<ReadRuleResult> ReadRuleAsync(ReadRuleParams parameters, CancellationToken cancellationToken) => _workbench.ReadRuleAsync(parameters, cancellationToken);

    [JsonRpcMethod("runExamples", UseSingleObjectParameterDeserialization = true)]
    public Task<RunExamplesResult> RunExamplesAsync(RunExamplesParams parameters, CancellationToken cancellationToken) => _workbench.RunExamplesAsync(parameters, cancellationToken);

    [JsonRpcMethod("validateRule", UseSingleObjectParameterDeserialization = true)]
    public ValidateRuleResult ValidateRule(ValidateRuleParams parameters, CancellationToken cancellationToken) => _workbench.ValidateRule(parameters, cancellationToken);

    private static string NormalizeType(string type) => type switch
    {
        "1" => "created",
        "3" => "deleted",
        "created" or "deleted" => type,
        _ => "changed",
    };

    private void Notify(string method, object parameters)
    {
        _ = NotifyAsync(method, parameters);
    }

    private async Task NotifyAsync(string method, object parameters)
    {
        try
        {
            await _rpc.NotifyWithParameterObjectAsync(method, parameters);
        }
        catch (Exception e) when (e is ConnectionLostException or ObjectDisposedException)
        {
            _log.Info($"{method} not sent: the client is gone");
        }
    }
}
