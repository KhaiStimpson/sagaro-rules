namespace Sagaro.Rules.Cli.Serve;

/// <summary>
/// The server's own file watching (<c>watchFiles: true</c>, Visual Studio): events under the root are collected and
/// handed over in one batch after a quiet period; bin/obj/.git are ignored; a buffer overflow asks for a full refresh.
/// </summary>
internal sealed class ServeFileWatcher : IDisposable
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(300);

    private readonly FileSystemWatcher _watcher;
    private readonly Action<IReadOnlyList<(string Path, string Type)>> _onChanges;
    private readonly Action _onOverflow;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, string> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly Timer _timer;

    private readonly Func<string, bool> _include;

    public ServeFileWatcher(string root, Action<IReadOnlyList<(string Path, string Type)>> onChanges, Action onOverflow, Func<string, bool>? include = null)
    {
        _include = include ?? (path => WorkspaceHost.Classify(path) != ChangeKind.Ignored);
        _onChanges = onChanges;
        _onOverflow = onOverflow;
        _timer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            InternalBufferSize = 64 * 1024,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.DirectoryName,
        };
        _watcher.Created += (_, e) => Add(e.FullPath, "created");
        _watcher.Changed += (_, e) => Add(e.FullPath, "changed");
        _watcher.Deleted += (_, e) => Add(e.FullPath, "deleted");
        _watcher.Renamed += (_, e) =>
        {
            Add(e.OldFullPath, "deleted");
            Add(e.FullPath, "created");
        };
        _watcher.Error += (_, _) => _onOverflow();
        _watcher.EnableRaisingEvents = true;
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _timer.Dispose();
    }

    private void Add(string path, string type)
    {
        if (!_include(path))
        {
            return;
        }

        lock (_gate)
        {
            _pending[path] = _pending.TryGetValue(path, out string? earlier) && earlier == "created" && type == "changed" ? earlier : type;
            _timer.Change(Quiet, Timeout.InfiniteTimeSpan);
        }
    }

    private void Flush()
    {
        List<(string, string)> batch;
        lock (_gate)
        {
            batch = [.. _pending.Select(kv => (kv.Key, kv.Value))];
            _pending.Clear();
        }

        if (batch.Count > 0)
        {
            _onChanges(batch);
        }
    }
}
