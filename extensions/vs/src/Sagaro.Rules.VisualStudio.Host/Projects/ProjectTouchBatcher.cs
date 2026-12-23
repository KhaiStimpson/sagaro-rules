namespace Sagaro.Rules.VisualStudio.Host.Projects;

/// <summary>The file operations <see cref="ProjectTouchBatcher"/> needs (real disk, or a fake in tests).</summary>
public interface IProjectFileSystem
{
    bool FileExists(string path);

    void SetLastWriteTimeUtc(string path, DateTime time);
}

/// <summary>The real file system.</summary>
public sealed class DiskProjectFileSystem : IProjectFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    public void SetLastWriteTimeUtc(string path, DateTime time) => File.SetLastWriteTimeUtc(path, time);
}

/// <summary>
/// Touches project files (timestamp only, content unchanged) so the project system re-evaluates the
/// <c>.sagaro/rules/**</c> glob and picks up a new rule file (docs/design.md, section 7.1).
/// Requests within <see cref="Delay"/> of each other are merged, and each project is touched once per batch, so a
/// repo-layer rule (every project) or several quick creates cause one re-evaluation per project.
/// </summary>
public sealed class ProjectTouchBatcher
{
    private readonly IProjectFileSystem _fileSystem;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly Func<DateTime> _utcNow;
    private readonly Action<string>? _log;
    private readonly object _gate = new();
    private readonly HashSet<string> _queued = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _order = [];
    private Task<IReadOnlyList<string>>? _flush;

    public ProjectTouchBatcher(
        IProjectFileSystem fileSystem,
        Func<TimeSpan, Task>? delay = null,
        Func<DateTime>? utcNow = null,
        Action<string>? log = null)
    {
        _fileSystem = fileSystem;
        _delay = delay ?? (d => Task.Delay(d));
#pragma warning disable SR5000 // The default for the injected clock: this is where the real one comes in.
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
#pragma warning restore SR5000
        _log = log;
    }

    /// <summary>How long to wait for more requests before touching.</summary>
    public static TimeSpan Delay { get; } = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Queues project files to touch. The task completes after the batch containing them is flushed, with the
    /// projects that batch touched. Paths that aren't .csproj/.vbproj/.fsproj or don't exist are skipped.
    /// </summary>
    public Task<IReadOnlyList<string>> TouchAsync(IEnumerable<string> projectFiles)
    {
        TaskCompletionSource<IReadOnlyList<string>>? started = null;
        Task<IReadOnlyList<string>> batch;
        lock (_gate)
        {
            foreach (string path in projectFiles)
            {
                if (IsProjectFile(path) && _queued.Add(path))
                {
                    _order.Add(path);
                }
            }

            if (_flush is null)
            {
                started = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
                _flush = started.Task;
            }

            batch = _flush;
        }

        if (started is not null)
        {
            _ = FlushAfterDelayAsync(started);
        }

        return batch;
    }

    public static bool IsProjectFile(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && (path!.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase));

    private async Task FlushAfterDelayAsync(TaskCompletionSource<IReadOnlyList<string>> completion)
    {
        try
        {
            completion.TrySetResult(await FlushAfterDelayCoreAsync().ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            completion.TrySetException(ex);
        }
    }

    private async Task<IReadOnlyList<string>> FlushAfterDelayCoreAsync()
    {
        await _delay(Delay).ConfigureAwait(false);

        List<string> batch;
        lock (_gate)
        {
            batch = [.. _order];
            _order.Clear();
            _queued.Clear();
            _flush = null;
        }

        List<string> touched = [];
        DateTime now = _utcNow();
        foreach (string path in batch)
        {
            try
            {
                if (!_fileSystem.FileExists(path))
                {
                    _log?.Invoke($"Not touching {path}: it doesn't exist.");
                    continue;
                }

                _fileSystem.SetLastWriteTimeUtc(path, now);
                touched.Add(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log?.Invoke($"Couldn't touch {path}: {ex.Message}");
            }
        }

        if (touched.Count > 0)
        {
            _log?.Invoke($"Touched {touched.Count} project file(s) so Visual Studio picks up the new rule.");
        }

        return touched;
    }
}
