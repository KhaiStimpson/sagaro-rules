using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Projects;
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

    public ServerSession Session => _session;

    public ProjectTouchBatcher Touch { get; }

    public ServerSnapshot Snapshot => _session.Snapshot;

    public string? Workspace => _session.Workspace;

    /// <summary>The webview's <c>setState</c> value; it comes back as <c>InitialState.persisted</c>.</summary>
    public JToken? PersistedState
    {
        get => _persistedState;
        set => _persistedState = value?.DeepClone();
    }

    /// <summary>Solution opened (or already open when the package loaded): start if the option says so.</summary>
    public async Task OnSolutionOpenedAsync()
    {
        string? workspace = await VsSolution.GetWorkspaceAsync();
        if (workspace is null)
        {
            return;
        }

        AutoStartMode mode = _package.Options.AutoStart;
        string? folder = Directory.Exists(workspace) ? workspace : Path.GetDirectoryName(workspace);
        if (!AutoStartPolicy.ShouldStart(mode, folder, new DiskDirectoryProbe()))
        {
            _log.WriteLine($"Not starting the server for {workspace} (Start the server: {mode}). Any Sagaro Rules command starts it.");
            return;
        }

        await StartAsync(workspace);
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
        await _session.StopAsync();
    }

    public void Dispose() => _session.Dispose();

    void IServerSessionListener.OnSnapshotChanged(ServerSnapshot snapshot, bool processLevel)
    {
        SnapshotChanged?.Invoke(this, new SnapshotChangedEventArgs(snapshot, processLevel));
        VsStatusBar.SetTextAsync(snapshot.ToStatusText()).FileAndForget("SagaroRules/StatusBar");
    }

    void IServerSessionListener.OnNotification(string method, JToken? parameters) =>
        Notification?.Invoke(this, new ServerNotificationEventArgs(method, parameters));

    void IServerSessionListener.OnLog(string line) => _log.WriteLine(line);

    void IServerSessionListener.OnCrashed(string message) =>
        _infoBar.ShowAsync(message).FileAndForget("SagaroRules/CrashInfoBar");

    private async Task StartAsync(string workspace)
    {
        await TaskScheduler.Default;
        await _session.StartAsync(workspace);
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
