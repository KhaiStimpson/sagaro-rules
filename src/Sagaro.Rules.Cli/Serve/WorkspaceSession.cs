using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Rules;
using StreamJsonRpc;

namespace Sagaro.Rules.Cli.Serve;

/// <summary>
/// One workspace for as long as the server runs: loads in the background, stays warm, follows file changes, unsaved buffers
/// and project reloads, and tells the client through <paramref name="notify"/> (method, params) when something changed.
/// </summary>
internal sealed class WorkspaceSession(ServerLog log, UserStore? store, Action<string, object> notify) : IDisposable
{
    private readonly WorkspaceHost _host = new();
    private readonly CancellationTokenSource _lifetime = new();
    private InitializeParams? _initialize;
    private ServeFileWatcher? _watcher;
    private ServeFileWatcher? _storeWatcher;
    private int _reloadsWanted;

    /// <summary>True once the workspace has loaded (a request would be answered without waiting for the load).</summary>
    public bool IsLoaded => _host.Loaded.IsCompletedSuccessfully;

    /// <summary>The workspace; only once <see cref="IsLoaded"/> (requests use <see cref="WorkspaceAsync"/>).</summary>
    public LoadedWorkspace Workspace => _host.Workspace;

    /// <summary>The current snapshot (files changed since the load included) and its version.</summary>
    public (Solution Solution, int Version) Current => _host.Current;

    /// <summary>True when the user store is on and the client speaks protocol 2 (a v1 client never sees store layers).</summary>
    public bool SeesStore => store is not null && (_initialize?.ProtocolVersion ?? 0) >= 2;

    /// <summary>Starts loading <paramref name="parameters"/>' workspace in the background; only once.</summary>
    public void Start(InitializeParams parameters)
    {
        if (Interlocked.CompareExchange(ref _initialize, parameters, null) is not null)
        {
            throw new LocalRpcException("The server is already initialized.") { ErrorCode = ErrorCodes.InvalidRequest };
        }

        log.Info($"initialize from {parameters.ClientName}: {parameters.Workspace} (watchFiles: {parameters.WatchFiles})");
        _ = Task.Run(() => LoadAsync(parameters, _lifetime.Token));
    }

    /// <summary>The loaded workspace (waits for the load; throws the load error as a <see cref="LocalRpcException"/>).</summary>
    public async Task<LoadedWorkspace> WorkspaceAsync(CancellationToken cancellationToken)
    {
        if (_initialize is null)
        {
            throw new LocalRpcException("Send initialize first.") { ErrorCode = ErrorCodes.WorkspaceNotLoaded };
        }

        try
        {
            await _host.Loaded.WaitAsync(cancellationToken);
            return _host.Workspace;
        }
        catch (WorkspaceLoadException e)
        {
            throw new LocalRpcException(e.Message) { ErrorCode = ErrorCodes.WorkspaceNotLoaded };
        }
    }

    /// <summary>An unsaved buffer's text, or null when it is closed or saved.</summary>
    public void SetBuffer(string path, string? text)
    {
        if (_host.SetBuffer(path, text) is { } version)
        {
            Notify("sagaro/solutionChanged", new SolutionChangedParams { Version = version, Paths = [path], Reason = "didChange" });
        }
    }

    /// <summary>Files changed on disk (from the client, or this session's own watcher).</summary>
    public void OnFilesChanged(IReadOnlyList<(string Path, string Type)> changes)
    {
        List<(string Path, string Type)> sources = [.. changes.Where(c => WorkspaceHost.Classify(c.Path) == ChangeKind.Source)];
        List<string> rules = [.. changes.Where(c => WorkspaceHost.Classify(c.Path) == ChangeKind.Rules).Select(c => c.Path)];
        bool reload = changes.Any(c => WorkspaceHost.Classify(c.Path) == ChangeKind.Project);
        if (rules.Count > 0)
        {
            Notify("sagaro/rulesChanged", new RulesChangedParams { Paths = rules });
        }

        if (reload)
        {
            _ = ReloadAsync("projectReloaded");
        }
        else if (sources.Count > 0 && _host.Loaded.IsCompletedSuccessfully && _host.ApplyDiskChanges(sources) is { } version)
        {
            Notify("sagaro/solutionChanged", new SolutionChangedParams { Version = version, Paths = [.. sources.Select(s => s.Path)], Reason = "fileChanged" });
        }
    }

    public void Notify(string method, object parameters) => notify(method, parameters);

    public void StopWatching()
    {
        _watcher?.Dispose();
        _watcher = null;
        _storeWatcher?.Dispose();
        _storeWatcher = null;
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        StopWatching();
        _host.Dispose();
        _lifetime.Dispose();
    }

    /// <summary>A rule, baseline, dismissal or settings file in the store, or a new folder there (not its msbuild/ folder).</summary>
    internal static bool IsStoreRuleFile(string path)
    {
        string p = path.Replace('\\', '/');
        // A new folder counts too: on Linux a file written into a just-created folder can arrive before the folder is watched.
        return !p.Contains("/msbuild/", StringComparison.OrdinalIgnoreCase)
            && (RuleLoader.IsYaml(p) || p.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || Directory.Exists(path));
    }

    private async Task LoadAsync(InitializeParams parameters, CancellationToken cancellationToken)
    {
        Stopwatch watch = Stopwatch.StartNew();
        Notify("sagaro/progress", new ProgressParams { Stage = "load", Message = $"Loading {Path.GetFileName(parameters.Workspace.TrimEnd('/', '\\'))}" });
        WorkspaceLoadResult result;
        try
        {
            result = await WorkspaceLoader.LoadAsync(parameters.Workspace, Directory.GetCurrentDirectory(), new Progress(this), cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            result = WorkspaceLoadResult.Failure($"The workspace didn't load: {e.Message}", ExitCodes.LoadFailed);
            log.Error(e.ToString());
        }

        if (result.Workspace is not { } workspace)
        {
            log.Error(result.Error!);
            _host.SetFailed(result.Error!);
            Notify("sagaro/workspaceLoaded", new WorkspaceLoadedParams { Workspace = parameters.Workspace, LoadMs = watch.ElapsedMilliseconds, Error = result.Error });
            return;
        }

        workspace.Rules = RuleSources.For(store, workspace.Root);
        _host.SetLoaded(workspace);
        IReadOnlyList<Project> projects = workspace.Projects;
        log.Info($"loaded {projects.Count} projects in {watch.ElapsedMilliseconds} ms");

        // Watch before saying the workspace loaded, so a change the client makes right after that isn't missed.
        if (parameters.WatchFiles)
        {
            _watcher = new ServeFileWatcher(workspace.Root, OnFilesChanged, () => _ = ReloadAsync("refresh"));
        }

        // Store files live outside the workspace, so no client forwards their changes: the server watches the store itself.
        if (SeesStore && store is not null && Directory.Exists(store.Home))
        {
            _storeWatcher = new ServeFileWatcher(
                store.Home,
                changes => Notify("sagaro/rulesChanged", new RulesChangedParams { Paths = [.. changes.Select(c => c.Path)] }),
                () => { },
                IsStoreRuleFile);
        }

        Notify("sagaro/workspaceLoaded", new WorkspaceLoadedParams
        {
            Workspace = workspace.TargetPath,
            ProjectCount = projects.Count,
            DocumentCount = projects.Sum(p => p.DocumentIds.Count),
            LoadMs = watch.ElapsedMilliseconds,
            Diagnostics = [.. workspace.Diagnostics.Select(d => new WorkspaceDiagnosticDto
            {
                Kind = d.StartsWith("error: ", StringComparison.Ordinal) ? "failure" : "warning",
                Message = d[(d.IndexOf(':', StringComparison.Ordinal) + 2)..],
            })],
            ProjectsNotLoaded = workspace.ProjectsNotLoaded.Count == 0 ? null : [.. workspace.ProjectsNotLoaded],
            Store = SeesStore && workspace.Rules is { Store: { } used, Repo: { } repo } ? new StoreInfoDto { Home = used.Home, RepoKey = repo.Key, RepoRoot = repo.Root } : null,
        });

        if (parameters.WarmUp != false)
        {
            await WarmUpAsync(projects, cancellationToken);
        }
    }

    private async Task WarmUpAsync(IReadOnlyList<Project> projects, CancellationToken cancellationToken)
    {
        Stopwatch watch = Stopwatch.StartNew();
        int done = 0;
        foreach (Project project in projects)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            await project.GetCompilationAsync(cancellationToken);
            Notify("sagaro/progress", new ProgressParams { Stage = "warmUp", Message = $"Compiled {project.Name}", Done = ++done, Total = projects.Count });
        }

        log.Info($"warm-up compiled {projects.Count} projects in {watch.ElapsedMilliseconds} ms");
    }

    /// <summary>Reloads the projects in the background (a project file changed, or the watcher overflowed).</summary>
    private async Task ReloadAsync(string reason)
    {
        // One reload at a time: a change during a reload might have come too late for it, so it gets another one after.
        if (!_host.Loaded.IsCompletedSuccessfully || Interlocked.Increment(ref _reloadsWanted) > 1)
        {
            return;
        }

        int handled;
        do
        {
            handled = Volatile.Read(ref _reloadsWanted);
            await ReloadOnceAsync(reason);
        }
        while (!_lifetime.IsCancellationRequested && Interlocked.Add(ref _reloadsWanted, -handled) > 0);
    }

    private async Task ReloadOnceAsync(string reason)
    {
        try
        {
            LoadedWorkspace current = _host.Workspace;
            WorkspaceLoadResult reloaded = await WorkspaceLoader.LoadPathAsync(current.TargetPath, progress: null, _lifetime.Token);
            if (reloaded.Workspace is { } workspace)
            {
                workspace.Rules = RuleSources.For(store, workspace.Root);
                int version = _host.Replace(workspace);
                Notify("sagaro/solutionChanged", new SolutionChangedParams { Version = version, Paths = [workspace.TargetPath], Reason = reason });
            }
            else
            {
                log.Error("reload failed: " + reloaded.Error);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (Exception e)
        {
            log.Error("reload failed: " + e);
        }
    }

    private sealed class Progress(WorkspaceSession session) : IProgress<string>
    {
        public void Report(string value) => session.Notify("sagaro/progress", new ProgressParams { Stage = "load", Message = value });
    }
}
