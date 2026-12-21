using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Editor;
using Sagaro.Rules.VisualStudio.Host.Protocol;
using Sagaro.Rules.VisualStudio.Host.Server;

namespace Sagaro.Rules.VisualStudio.Host.Bridge;

/// <summary>What the bridge asks of the IDE (the tool window and the package implement it).</summary>
public interface IBridgeHost
{
    /// <summary>Answers <c>getInitialState</c>.</summary>
    JObject GetInitialState();

    /// <summary>Answers <c>restartServer</c>: resolves once the restart has begun.</summary>
    Task RestartServerAsync();

    /// <summary><c>openLocation</c>: open the file and select the zero-based range.</summary>
    void OpenLocation(string path, LspRange? range);

    /// <summary><c>showInfo</c>: a native notification.</summary>
    void ShowInfo(string message, string kind);

    /// <summary><c>setState</c>: keep it; it comes back as <c>InitialState.persisted</c>.</summary>
    void SetState(JToken? state);

    /// <summary>
    /// A <c>createRule</c> or <c>dismissSuggestion</c> wrote a file the analyzer hasn't seen: touch
    /// <paramref name="projectFiles"/> so the IDE picks it up (only called when there is something to reload).
    /// </summary>
    void ReloadProjects(IReadOnlyList<string> projectFiles);
}

/// <summary>
/// The webview bridge (extensions/webview/README.md): routes the UI's messages to the server or the host and posts
/// replies and notifications back. Host notifications are held back until the UI sends <c>ready</c>.
/// </summary>
public sealed class BridgeRouter
{
    private readonly IServerRequests _server;
    private readonly IBridgeHost _host;
    private readonly Action<string> _postToUi;
    private readonly object _gate = new();
    private readonly Dictionary<long, CancellationTokenSource> _pending = [];
    private bool _ready;

    /// <param name="server">Where server requests go.</param>
    /// <param name="host">The IDE side.</param>
    /// <param name="postToUi">Posts one JSON message to the page (<c>PostWebMessageAsJson</c>); must be thread-safe.</param>
    public BridgeRouter(IServerRequests server, IBridgeHost host, Action<string> postToUi)
    {
        _server = server;
        _host = host;
        _postToUi = postToUi;
    }

    /// <summary>The UI has sent <c>ready</c> since the page last loaded.</summary>
    public bool IsReady
    {
        get
        {
            lock (_gate)
            {
                return _ready;
            }
        }
    }

    /// <summary>The page is (re)loading: notifications wait for <c>ready</c> again, and in-flight requests are dropped.</summary>
    public void Reset()
    {
        List<CancellationTokenSource> pending;
        lock (_gate)
        {
            _ready = false;
            pending = [.. _pending.Values];
            _pending.Clear();
        }

        foreach (CancellationTokenSource cts in pending)
        {
            Cancel(cts);
        }
    }

    /// <summary>Sends a notification to the UI if it is ready. Returns false (and drops it) otherwise.</summary>
    public bool Notify(string method, JToken? parameters)
    {
        if (!IsReady)
        {
            return false;
        }

        Post(new JObject { ["type"] = "notification", ["method"] = method, ["params"] = parameters?.DeepClone() ?? JValue.CreateNull() });
        return true;
    }

    /// <summary>Handles one message from the page (<c>WebMessageAsJson</c>). Never throws for bad input.</summary>
    public async Task HandleMessageAsync(string json)
    {
        JObject? message;
        try
        {
            message = JToken.Parse(json) as JObject;
        }
        catch (JsonException)
        {
            return;
        }

        if (message is null)
        {
            return;
        }

        string? type = (string?)message["type"];
        switch (type)
        {
            case "request":
                await HandleRequestAsync(message).ConfigureAwait(false);
                break;
            case "cancel":
                HandleCancel(message);
                break;
            case "notification":
                HandleNotification(message);
                break;
            default:
                break;
        }
    }

    private async Task HandleRequestAsync(JObject message)
    {
        if (message["id"] is not JValue { Type: JTokenType.Integer } idToken)
        {
            return;
        }

        long id = (long)idToken;
        string method = (string?)message["method"] ?? "";
        JToken? parameters = message["params"];

        CancellationTokenSource cts = new();
        lock (_gate)
        {
            if (_pending.TryGetValue(id, out CancellationTokenSource? previous))
            {
                previous.Cancel();
            }

            _pending[id] = cts;
        }

        try
        {
            JToken? result = await DispatchAsync(method, parameters, cts.Token).ConfigureAwait(false);
            PostResponse(id, result);
        }
        catch (BridgeException ex)
        {
            PostError(id, ex);
        }
        catch (OperationCanceledException)
        {
            PostError(id, new BridgeException(BridgeException.RequestCancelled, "The request was cancelled."));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            PostError(id, new BridgeException(BridgeException.InternalError, ex.Message));
        }
        finally
        {
            lock (_gate)
            {
                if (_pending.TryGetValue(id, out CancellationTokenSource? current) && ReferenceEquals(current, cts))
                {
                    _pending.Remove(id);
                }
            }

            cts.Dispose();
        }
    }

    private async Task<JToken?> DispatchAsync(string method, JToken? parameters, CancellationToken cancellationToken)
    {
        switch (method)
        {
            case ProtocolNames.GetInitialState:
                return _host.GetInitialState();
            case ProtocolNames.RestartServer:
                await _host.RestartServerAsync().ConfigureAwait(false);
                return JValue.CreateNull();
            default:
                break;
        }

        if (!ProtocolNames.IsServerMethod(method))
        {
            throw new BridgeException(BridgeException.MethodNotFound, $"Unknown request: {method}");
        }

        JToken? result = await _server.RequestAsync(method, parameters, cancellationToken).ConfigureAwait(false);
        bool writesFile = method == ProtocolNames.DismissSuggestion || (method == ProtocolNames.CreateRule && !IsDryRun(parameters));

        // Older servers answer a dismissal with null; one into an existing dismissed.yaml has nothing to reload.
        if (writesFile && result is JObject written && ProjectsToReload(written) is { Count: > 0 } projects)
        {
            _host.ReloadProjects(projects);
        }

        return result;
    }

    private static List<string> ProjectsToReload(JObject result) =>
        result["projectsToReload"] is JArray array
            ? [.. array.Where(t => t.Type == JTokenType.String).Select(t => (string)t!)]
            : [];

    private static bool IsDryRun(JToken? parameters) =>
        parameters is JObject p && p["dryRun"]?.Type == JTokenType.Boolean && (bool)p["dryRun"]!;

    private void HandleCancel(JObject message)
    {
        if (message["id"] is not JValue { Type: JTokenType.Integer } idToken)
        {
            return;
        }

        CancellationTokenSource? cts;
        lock (_gate)
        {
            _pending.TryGetValue((long)idToken, out cts);
        }

        if (cts is not null)
        {
            Cancel(cts);
        }
    }

    private static void Cancel(CancellationTokenSource cts)
    {
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Finished in the meantime.
        }
    }

    private void HandleNotification(JObject message)
    {
        string? method = (string?)message["method"];
        JToken? parameters = message["params"];
        switch (method)
        {
            case ProtocolNames.Ready:
                lock (_gate)
                {
                    _ready = true;
                }

                break;
            case ProtocolNames.OpenLocation:
                string? path = parameters.StringOrNull("path");
                if (!string.IsNullOrEmpty(path))
                {
                    _host.OpenLocation(path!, LspRange.TryParse(parameters?["range"]));
                }

                break;
            case ProtocolNames.ShowInfo:
                string? text = parameters.StringOrNull("message");
                if (!string.IsNullOrEmpty(text))
                {
                    _host.ShowInfo(text!, parameters.StringOrNull("kind") ?? "info");
                }

                break;
            case ProtocolNames.SetState:
                _host.SetState(parameters?["state"]);
                break;
            default:
                break;
        }
    }

    private void PostResponse(long id, JToken? result) =>
        Post(new JObject { ["type"] = "response", ["id"] = id, ["result"] = result ?? JValue.CreateNull() });

    private void PostError(long id, BridgeException error) =>
        Post(new JObject { ["type"] = "response", ["id"] = id, ["error"] = error.ToErrorJson() });

    private void Post(JObject message) => _postToUi(message.ToString(Formatting.None));
}
