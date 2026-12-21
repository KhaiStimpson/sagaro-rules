using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Editor;
using Sagaro.Rules.VisualStudio.Host.Projects;
using Sagaro.Rules.VisualStudio.Host.Protocol;
using Sagaro.Rules.VisualStudio.Host.Server;
using Sagaro.Rules.VisualStudio.Ide;

namespace Sagaro.Rules.VisualStudio;

/// <summary>
/// The package's one server: started for the open solution (by policy on open, or on demand), stopped when the
/// solution closes or VS exits, restarted on request. Reports status to the status bar, logs to the Output pane, and
/// shows an info bar with Restart when the server dies. Tool windows subscribe to <see cref="Notification"/> and
/// <see cref="SnapshotChanged"/>.
/// </summary>
internal sealed class ServerHost : IServerSessionListener, IDisposable
{
    private readonly SagaroRulesPackage _package;
    private readonly VsOutputLog _log;
    private readonly CrashInfoBar _infoBar;
    private readonly ServerSession _session;
    private JToken? _persistedState;
    private IReadOnlyList<ProjectInfo>? _serverProjects;

    public ServerHost(SagaroRulesPackage package, VsOutputLog log)
    {
        _package = package;
        _log = log;
        _infoBar = new CrashInfoBar(RestartAsync, _log.ShowAsync);
        _session = new ServerSession(new ProcessServerLauncher(), ResolveLaunch, this);
        Touch = new ProjectTouchBatcher(new DiskProjectFileSystem(), log: _log.WriteLine);
    }

    /// <summary>A server notification for the webview (background thread).</summary>
    public event EventHandler<ServerNotificationEventArgs>? Notification;

    /// <summary>The snapshot changed; <c>processLevel</c> means the webview should get <c>host/serverStatus</c>.</summary>
    public event EventHandler<SnapshotChangedEventArgs>? SnapshotChanged;

    /// <summary>A (re)started server answered <c>initialize</c>; the args carry its layers (<c>host/capabilities</c>).</summary>
    public event EventHandler<ServerNotificationEventArgs>? Initialized;

    /// <summary>The layers the running server offers, for <c>InitialState.capabilities</c>; null until it has initialized.</summary>
    public JObject? Capabilities => HostCapabilities.ToJson(_session.ServerInfo);

    public ServerSession Session => _session;

    public ProjectTouchBatcher Touch { get; }

    public ServerSnapshot Snapshot => _session.Snapshot;

    public string? Workspace => _session.Workspace;

    /// <summary>The projects the server analyzes (<c>listProjects</c>), once the workspace has loaded; null before.</summary>
    public IReadOnlyList<ProjectInfo>? ServerProjects => _serverProjects;

    /// <summary>The webview's <c>setState</c> value; it comes back as <c>InitialState.persisted</c>.</summary>
    public JToken? PersistedState
    {
        get => _persistedState;
        set => _persistedState = value?.DeepClone();
    }

    /// <summary>A solution finished loading (or was already loaded when the package loaded): start if the option says so.</summary>
    public async Task OnSolutionOpenedAsync()
    {
        string? workspace = await VsSolution.GetWorkspaceAsync();
        AutoStartMode mode = _package.Options.AutoStart;
        string? running = _session.IsRunning ? _session.Workspace : null;
        SolutionStartAction action = AutoStartPolicy.Decide(workspace, running, mode, new DiskDirectoryProbe());
        _log.WriteLine($"Solution loaded: {workspace ?? "(none)"}; start the server: {mode} → {action}");
        if (action == SolutionStartAction.SkippedByPolicy)
        {
            await VsStatusBar.SetTextAsync("Sagaro Rules: no .sagaro folder here; the server starts when you use a Sagaro Rules command.");
        }

        if (action == SolutionStartAction.Start)
        {
            await StartAsync(workspace!);
        }
    }
    /// <summary>Starts the server for the open solution unless it is already running (or starting) for it.</summary>
    public async Task EnsureStartedAsync()
    {
        string? workspace = await VsSolution.GetWorkspaceAsync();
        if (workspace is null)
        {
            await VsStatusBar.SetTextAsync("Sagaro Rules: open a solution first.");
            return;
        }

        if (_session.IsRunning && string.Equals(_session.Workspace, workspace, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await StartAsync(workspace);
    }

    public async Task RestartAsync()
    {
        await TaskScheduler.Default;
        if (_session.Workspace is null)
        {
            await EnsureStartedAsync();
            return;
        }

        await _session.RestartAsync();
    }

    public async Task StopAsync()
    {
        await TaskScheduler.Default;
        ForgetSolution();
        await _session.StopAsync();
    }

    public void Dispose() => _session.Dispose();

    void IServerSessionListener.OnSnapshotChanged(ServerSnapshot snapshot, bool processLevel)
    {
        SnapshotChanged?.Invoke(this, new SnapshotChangedEventArgs(snapshot, processLevel));
        VsStatusBar.SetTextAsync(snapshot.ToStatusText()).FileAndForget("SagaroRules/StatusBar");
    }

    void IServerSessionListener.OnNotification(string method, JToken? parameters)
    {
        if (method == ProtocolNames.WorkspaceLoaded && parameters?["error"] is null)
        {
            RefreshProjectsAsync().FileAndForget("SagaroRules/ListProjects");
        }

        Notification?.Invoke(this, new ServerNotificationEventArgs(method, parameters));
    }

    /// <summary>
    /// <c>generalizeSelection</c> for Create Rule from Selection: the draft, or null when the server doesn't have the
    /// method, can't generalize the selection, or doesn't answer within <paramref name="timeout"/> (still loading).
    /// </summary>
    public async Task<JObject?> TryGeneralizeSelectionAsync(string path, LspRange range, TimeSpan timeout)
    {
        await TaskScheduler.Default;
        if (_session.ServerInfo is not null && !_session.Supports(ProtocolNames.GeneralizeSelection))
        {
            return null;
        }

        JObject parameters = new()
        {
            ["path"] = path,
            ["range"] = new JObject
            {
                ["start"] = new JObject { ["line"] = range.Start.Line, ["character"] = range.Start.Character },
                ["end"] = new JObject { ["line"] = range.End.Line, ["character"] = range.End.Character },
            },
        };
        using CancellationTokenSource cts = new(timeout);
        try
        {
            JToken? result = await _session.RequestAsync(ProtocolNames.GeneralizeSelection, parameters, cts.Token);
            return result?["draft"] as JObject;
        }
        catch (BridgeException ex)
        {
            _log.WriteLine($"generalizeSelection: {ex.Message}");
        }
        catch (OperationCanceledException)
        {
            _log.WriteLine("generalizeSelection didn't answer in time; opening the editor without a draft.");
        }

        return null;
    }

    void IServerSessionListener.OnInitialized(InitializeResult result) =>
        Initialized?.Invoke(this, new ServerNotificationEventArgs(ProtocolNames.HostCapabilities, HostCapabilities.ToJson(result)));

    void IServerSessionListener.OnLog(string line) => _log.WriteLine(line);

    void IServerSessionListener.OnCrashed(string message) =>
        _infoBar.ShowAsync(message).FileAndForget("SagaroRules/CrashInfoBar");

    private async Task RefreshProjectsAsync()
    {
        await TaskScheduler.Default;
        if (!_session.Supports(ProtocolNames.ListProjects))
        {
            return;
        }

        try
        {
            JToken? result = await _session.RequestAsync(ProtocolNames.ListProjects, new JObject(), CancellationToken.None);
            _serverProjects = ProjectInfo.ParseList(result);
        }
        catch (BridgeException ex)
        {
            _log.WriteLine($"listProjects: {ex.Message}");
        }
    }

    private async Task StartAsync(string workspace)
    {
        await TaskScheduler.Default;
        if (!string.Equals(_session.Workspace, workspace, StringComparison.OrdinalIgnoreCase))
        {
            ForgetSolution();
        }

        await _session.StartAsync(workspace);
    }

    /// <summary>The next solution's page mustn't open with this one's projects or half-written rule.</summary>
    private void ForgetSolution()
    {
        _serverProjects = null;
        _persistedState = null;
    }

    private ServerLaunchResult ResolveLaunch(string workingDirectory)
    {
        string bundled = Path.Combine(SagaroRulesPackage.InstallDirectory, "server");
        ServerLocatorInputs inputs = ServerLocatorInputs.FromEnvironment(_package.Options.ServerPath, bundled, workingDirectory);
        return ServerLocator.Resolve(inputs, File.Exists);
    }
}

internal sealed class SnapshotChangedEventArgs(ServerSnapshot snapshot, bool processLevel) : EventArgs
{
    public ServerSnapshot Snapshot { get; } = snapshot;

    public bool ProcessLevel { get; } = processLevel;
}
