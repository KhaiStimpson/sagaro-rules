using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Protocol;

namespace Sagaro.Rules.VisualStudio.Host.Server;

/// <summary>What the session tells the IDE. Called on background threads.</summary>
public interface IServerSessionListener
{
    /// <summary>The snapshot changed (status bar, <c>host/serverStatus</c>).</summary>
    void OnSnapshotChanged(ServerSnapshot snapshot, bool processLevel);

    /// <summary>A server notification, to forward to the UI.</summary>
    void OnNotification(string method, JToken? parameters);

    /// <summary>A (re)started server answered <c>initialize</c>: the UI learns which rule layers it offers.</summary>
    void OnInitialized(InitializeResult result);

    /// <summary>A line for the Output window: the server's stderr, or the host's own note.</summary>
    void OnLog(string line);

    /// <summary>The server stopped without being asked to (offer Restart).</summary>
    void OnCrashed(string message);
}

/// <summary>Sends requests to whichever server is current. <see cref="BridgeRouter"/> uses it.</summary>
public interface IServerRequests
{
    Task<JToken?> RequestAsync(string method, JToken? parameters, CancellationToken cancellationToken);
}

/// <summary>
/// One server for one workspace: start (launch, connect, <c>initialize</c>), track status from notifications, stop
/// (<c>shutdown</c>/<c>exit</c>, then kill), restart. Requests sent while the server starts wait for it.
/// </summary>
public sealed class ServerSession : IServerRequests, IDisposable
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(3);

    private readonly IServerLauncher _launcher;
    private readonly Func<string, ServerLaunchResult> _resolveLaunch;
    private readonly IServerSessionListener _listener;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _lifecycle = new(1, 1);

    private ServerSnapshot _snapshot = ServerSnapshot.Stopped;
    private Running? _running;
    private TaskCompletionSource<ServerConnection> _connected = NewConnectedSource();
    private int _generation;
    private InitializeResult? _serverInfo;

    /// <param name="launcher">Starts the process.</param>
    /// <param name="resolveLaunch">Finds the server for a workspace folder (see <see cref="ServerLocator"/>).</param>
    /// <param name="listener">The IDE side.</param>
    public ServerSession(IServerLauncher launcher, Func<string, ServerLaunchResult> resolveLaunch, IServerSessionListener listener)
    {
        _launcher = launcher;
        _resolveLaunch = resolveLaunch;
        _listener = listener;
    }

    /// <summary>The solution (or folder) the current or last server loaded.</summary>
    public string? Workspace { get; private set; }

    public ServerSnapshot Snapshot
    {
        get
        {
            lock (_gate)
            {
                return _snapshot;
            }
        }
    }

    /// <summary>The running server's <c>initialize</c> answer; null until it has initialized.</summary>
    public InitializeResult? ServerInfo
    {
        get
        {
            lock (_gate)
            {
                return _serverInfo;
            }
        }
    }

    /// <summary>Whether the running server lists <paramref name="method"/> in <c>capabilities.methods</c>.</summary>
    public bool Supports(string method) => ServerInfo?.Capabilities.Methods.Contains(method, StringComparer.Ordinal) == true;

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _running is not null;
            }
        }
    }

    /// <summary>Starts a server for <paramref name="workspace"/>, stopping any other first.</summary>
    public async Task StartAsync(string workspace, CancellationToken cancellationToken = default)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopCoreAsync(ServerStatus.Stopped, null).ConfigureAwait(false);
            await StartCoreAsync(workspace, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    /// <summary>Stops and starts the server for the same workspace (Restart Server, the UI's Retry).</summary>
    public async Task RestartAsync(CancellationToken cancellationToken = default)
    {
        string? workspace = Workspace;
        if (workspace is null)
        {
            return;
        }

        _listener.OnLog("Restarting the server.");
        await StartAsync(workspace, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Stops the server on purpose (solution closed, VS exiting).</summary>
    public async Task StopAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopCoreAsync(ServerStatus.Stopped, null).ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task<JToken?> RequestAsync(string method, JToken? parameters, CancellationToken cancellationToken)
    {
        Task<ServerConnection> connected;
        lock (_gate)
        {
            if (_running is null && _snapshot.Status is ServerStatus.Stopped or ServerStatus.Failed)
            {
                throw new BridgeException(
                    BridgeException.ServerNotRunning,
                    _snapshot.Message ?? "The Sagaro Rules server isn't running. Open a solution, or use Restart Server.");
            }

            connected = _connected.Task;
        }

        // Wait for initialize to finish (or the start to fail); the server itself queues requests until the load is done.
        TaskCompletionSource<bool> cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using (cancellationToken.Register(() => cancelled.TrySetResult(true)))
        {
            Task first = await Task.WhenAny(connected, cancelled.Task).ConfigureAwait(false);
            if (first != connected)
            {
                throw new OperationCanceledException(cancellationToken);
            }
        }

        ServerConnection connection = await connected.ConfigureAwait(false);
        return await connection.RequestAsync(method, parameters, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        Running? running;
        lock (_gate)
        {
            running = _running;
            _running = null;
            _generation++;
        }

        if (running is not null)
        {
            running.Connection.Dispose();
            running.Process.Kill();
            running.Process.Dispose();
        }

        _lifecycle.Dispose();
    }

    private static TaskCompletionSource<ServerConnection> NewConnectedSource() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task StartCoreAsync(string workspace, CancellationToken cancellationToken)
    {
        Workspace = workspace;
        string workingDirectory = WorkingDirectoryFor(workspace);
        ServerLaunchResult launch = _resolveLaunch(workingDirectory);
        if (launch.Spec is null)
        {
            Fail(launch.Error ?? "The Sagaro Rules server wasn't found.");
            return;
        }

        int generation;
        lock (_gate)
        {
            generation = ++_generation;
            if (_connected.Task.IsCompleted)
            {
                _connected = NewConnectedSource();
            }
        }

        SetSnapshot(_ => new ServerSnapshot(ServerStatus.Starting), processLevel: true);
        _listener.OnLog($"Starting {launch.Spec} in {launch.Spec.WorkingDirectory}");

        IServerProcess process;
        try
        {
            process = _launcher.Start(launch.Spec, _listener.OnLog);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            Fail($"The Sagaro Rules server couldn't start: {ex.Message}");
            return;
        }

        ServerConnection connection = new(process.Input, process.Output);
        connection.NotificationReceived += (_, e) => OnServerNotification(generation, e.Method, e.Parameters);
        lock (_gate)
        {
            _running = new Running(process, connection);
        }

        _ = WatchExitAsync(generation, process);

        InitializeResult result;
        try
        {
            result = await connection
                .InitializeAsync(InitializeParams.ForWorkspace(workspace), cancellationToken)
                .ConfigureAwait(false);
            _listener.OnLog(
                $"Server {result.ServerVersion} (protocol {result.ProtocolVersion}, MSBuild {result.MsBuildVersion}, Roslyn {result.RoslynVersion}) is loading {workspace}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            if (IsCurrent(generation))
            {
                _listener.OnLog($"initialize failed: {ex.Message}");
                await StopCoreAsync(ServerStatus.Failed, $"The Sagaro Rules server didn't start: {ex.Message}").ConfigureAwait(false);
                _listener.OnCrashed($"The Sagaro Rules server didn't start: {ex.Message}");
            }

            return;
        }

        lock (_gate)
        {
            if (generation != _generation)
            {
                return;
            }

            _serverInfo = result;
            _connected.TrySetResult(connection);
        }

        if (result.ProtocolVersion < ProtocolNames.ProtocolVersion)
        {
            _listener.OnLog($"The server speaks protocol {result.ProtocolVersion}, so rules go in the repo or a project only (no user store).");
        }

        _listener.OnInitialized(result);

        // A notification may already have moved the status on; only move Starting forward.
        SetSnapshot(s => s.Status == ServerStatus.Starting ? s.WithStatus(ServerStatus.Loading) : s, processLevel: false);
    }

    private async Task StopCoreAsync(ServerStatus finalStatus, string? message)
    {
        Running? running;
        TaskCompletionSource<ServerConnection> connected;
        lock (_gate)
        {
            running = _running;
            _running = null;
            _serverInfo = null;
            _generation++;
            connected = _connected;
            _connected = NewConnectedSource();
        }

        connected.TrySetException(new BridgeException(
            BridgeException.ServerNotRunning, message ?? "The Sagaro Rules server was stopped."));
        _ = connected.Task.Exception; // observed

        if (running is not null)
        {
            if (finalStatus == ServerStatus.Stopped)
            {
                await running.Connection.ShutdownAsync(ShutdownTimeout).ConfigureAwait(false);
                Task exited = running.Process.Exited;
                Task timeout = Task.Delay(ShutdownTimeout);
                await Task.WhenAny(exited, timeout).ConfigureAwait(false);
            }

            running.Process.Kill();
            running.Connection.Dispose();
            running.Process.Dispose();
            _listener.OnLog(finalStatus == ServerStatus.Stopped ? "Server stopped." : $"Server stopped: {message}");
        }

        bool wasRunning = running is not null;
        if (wasRunning || finalStatus == ServerStatus.Failed)
        {
            SetSnapshot(_ => new ServerSnapshot(finalStatus, message), processLevel: true);
        }
    }

    private async Task WatchExitAsync(int generation, IServerProcess process)
    {
        // Exited completes from the OS process-exit event on the thread pool; it never needs the UI thread to finish,
        // so awaiting it here can't deadlock (VSTHRD003 guards against tasks that do).
#pragma warning disable VSTHRD003
        int exitCode = await process.Exited.ConfigureAwait(false);
#pragma warning restore VSTHRD003
        if (!IsCurrent(generation))
        {
            return; // stopped or restarted on purpose
        }

        string message = $"The Sagaro Rules server stopped unexpectedly (exit code {exitCode}). See Output > Sagaro Rules.";
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!IsCurrent(generation))
            {
                return;
            }

            await StopCoreAsync(ServerStatus.Failed, message).ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }

        _listener.OnCrashed(message);
    }

    private void OnServerNotification(int generation, string method, JToken? parameters)
    {
        if (!IsCurrent(generation))
        {
            return;
        }

        SetSnapshot(s => s.Apply(method, parameters), processLevel: false);
        _listener.OnNotification(method, parameters);
    }

    private void Fail(string message)
    {
        _listener.OnLog(message);
        lock (_gate)
        {
            _connected.TrySetException(new BridgeException(BridgeException.ServerNotRunning, message));
            _ = _connected.Task.Exception;
        }

        SetSnapshot(_ => new ServerSnapshot(ServerStatus.Failed, message), processLevel: true);
        _listener.OnCrashed(message);
    }

    private bool IsCurrent(int generation)
    {
        lock (_gate)
        {
            return generation == _generation && _running is not null;
        }
    }

    private void SetSnapshot(Func<ServerSnapshot, ServerSnapshot> update, bool processLevel)
    {
        ServerSnapshot next;
        lock (_gate)
        {
            next = update(_snapshot);
            if (ReferenceEquals(next, _snapshot))
            {
                return;
            }

            _snapshot = next;
        }

        _listener.OnSnapshotChanged(next, processLevel);
    }

    /// <summary>The folder the server runs in: the solution's folder, or the workspace itself when it is a folder.</summary>
    public static string WorkingDirectoryFor(string workspace) =>
        Directory.Exists(workspace) ? workspace : Path.GetDirectoryName(workspace) ?? workspace;

    private sealed class Running(IServerProcess process, ServerConnection connection)
    {
        public IServerProcess Process { get; } = process;

        public ServerConnection Connection { get; } = connection;
    }
}
