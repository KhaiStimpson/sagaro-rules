using Newtonsoft.Json.Linq;

namespace Sagaro.Rules.VisualStudio.Host.Server;

/// <summary>Where the server is (bridge <c>ServerStatus</c>).</summary>
public enum ServerStatus
{
    /// <summary>Shut down on purpose, or never started.</summary>
    Stopped,

    /// <summary>Process launched, not initialized.</summary>
    Starting,

    /// <summary>Initialized; the workspace is still loading.</summary>
    Loading,

    /// <summary><c>sagaro/workspaceLoaded</c> arrived without an error.</summary>
    Ready,

    /// <summary>The process exited, failed to start, or the load reported an error.</summary>
    Failed,
}

/// <summary>What the host knows about the server, for <c>InitialState.server</c> and the status bar. Immutable.</summary>
public sealed class ServerSnapshot
{
    public ServerSnapshot(ServerStatus status, string? message = null, JToken? progress = null, JToken? workspaceLoaded = null)
    {
        Status = status;
        Message = message;
        Progress = progress;
        WorkspaceLoaded = workspaceLoaded;
    }

    public static ServerSnapshot Stopped { get; } = new(ServerStatus.Stopped);

    public ServerStatus Status { get; }

    /// <summary>Why the server failed or stopped, in plain words.</summary>
    public string? Message { get; }

    /// <summary>The last <c>sagaro/progress</c> params.</summary>
    public JToken? Progress { get; }

    /// <summary>The last <c>sagaro/workspaceLoaded</c> params.</summary>
    public JToken? WorkspaceLoaded { get; }

    public ServerSnapshot WithStatus(ServerStatus status, string? message = null) =>
        new(status, message, Progress, WorkspaceLoaded);

    /// <summary>Folds a server notification into the snapshot (the same derivation the UI does).</summary>
    public ServerSnapshot Apply(string method, JToken? parameters)
    {
        if (method == Protocol.ProtocolNames.Progress)
        {
            ServerStatus status = Status is ServerStatus.Starting or ServerStatus.Loading ? ServerStatus.Loading : Status;
            return new ServerSnapshot(status, Message, parameters, WorkspaceLoaded);
        }

        if (method == Protocol.ProtocolNames.WorkspaceLoaded)
        {
            string? error = parameters?["error"]?.Type == JTokenType.String ? (string?)parameters["error"] : null;
            return string.IsNullOrEmpty(error)
                ? new ServerSnapshot(ServerStatus.Ready, null, Progress, parameters)
                : new ServerSnapshot(ServerStatus.Failed, error, Progress, parameters);
        }

        return this;
    }

    public static string ToWire(ServerStatus status) => status switch
    {
        ServerStatus.Starting => "starting",
        ServerStatus.Loading => "loading",
        ServerStatus.Ready => "ready",
        ServerStatus.Failed => "failed",
        _ => "stopped",
    };

    /// <summary><c>ServerSnapshot</c> as the bridge sends it in <c>InitialState.server</c>.</summary>
    public JObject ToJson()
    {
        JObject json = new() { ["status"] = ToWire(Status) };
        if (Message is not null)
        {
            json["message"] = Message;
        }

        if (Progress is not null && Progress.Type != JTokenType.Null)
        {
            json["progress"] = Progress.DeepClone();
        }

        if (WorkspaceLoaded is not null && WorkspaceLoaded.Type != JTokenType.Null)
        {
            json["workspaceLoaded"] = WorkspaceLoaded.DeepClone();
        }

        return json;
    }

    /// <summary>Short text for the VS status bar.</summary>
    public string ToStatusText()
    {
        switch (Status)
        {
            case ServerStatus.Starting:
                return "Sagaro Rules: starting the server…";
            case ServerStatus.Loading:
                string? progressMessage = Progress?["message"]?.Type == JTokenType.String ? (string?)Progress["message"] : null;
                int? done = Progress?["done"]?.Type == JTokenType.Integer ? (int?)Progress["done"] : null;
                int? total = Progress?["total"]?.Type == JTokenType.Integer ? (int?)Progress["total"] : null;
                string counts = done is not null && total is not null ? $" ({done}/{total})" : "";
                return string.IsNullOrEmpty(progressMessage)
                    ? "Sagaro Rules: loading the solution…"
                    : $"Sagaro Rules: {progressMessage}{counts}";
            case ServerStatus.Ready:
                int projects = WorkspaceLoaded?["projectCount"]?.Type == JTokenType.Integer ? (int)WorkspaceLoaded["projectCount"]! : 0;
                return projects == 1 ? "Sagaro Rules: ready (1 project)" : $"Sagaro Rules: ready ({projects} projects)";
            case ServerStatus.Failed:
                return string.IsNullOrEmpty(Message) ? "Sagaro Rules: the server stopped" : $"Sagaro Rules: {Message}";
            default:
                return "Sagaro Rules: server stopped";
        }
    }
}
