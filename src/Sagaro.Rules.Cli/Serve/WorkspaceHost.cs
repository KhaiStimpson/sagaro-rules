using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Baselines;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Serve;

/// <summary>
/// serve's view of the workspace: one immutable <see cref="Solution"/> snapshot, swapped on every change (unsaved
/// buffers, files on disk, project reloads), with a version number clients see in previews and notifications.
/// </summary>
internal sealed class WorkspaceHost : IDisposable
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, string> _overlays = new(StringComparer.OrdinalIgnoreCase);
    private readonly TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private LoadedWorkspace? _workspace;
    private Solution? _solution;
    private int _version;

    /// <summary>Completes when the workspace has loaded; faults with the load error.</summary>
    public Task Loaded => _loaded.Task;

    public (Solution Solution, int Version) Current
    {
        get
        {
            lock (_gate)
            {
                return (_solution ?? throw new InvalidOperationException("The workspace hasn't loaded."), _version);
            }
        }
    }

    public LoadedWorkspace Workspace => _workspace ?? throw new InvalidOperationException("The workspace hasn't loaded.");

    public void SetLoaded(LoadedWorkspace workspace)
    {
        lock (_gate)
        {
            _workspace = workspace;
            _solution = ApplyOverlays(workspace.Solution);
            _version++;
        }

        _loaded.TrySetResult();
    }

    public void SetFailed(string error) => _loaded.TrySetException(new WorkspaceLoadException(error));

    /// <summary>Replaces the workspace after a project reload, keeping unsaved buffers.</summary>
    public int Replace(LoadedWorkspace workspace)
    {
        LoadedWorkspace? old;
        int version;
        lock (_gate)
        {
            old = _workspace;
            _workspace = workspace;
            _solution = ApplyOverlays(workspace.Solution);
            version = ++_version;
        }

        if (!ReferenceEquals(old, workspace))
        {
            old?.Dispose();
        }

        return version;
    }

    /// <summary>An unsaved buffer (<paramref name="text"/>), or back to the file on disk (null). Returns the new version, or null when the file isn't in the solution.</summary>
    public int? SetBuffer(string path, string? text)
    {
        lock (_gate)
        {
            if (text is null)
            {
                _overlays.Remove(Path.GetFullPath(path));
            }
            else
            {
                _overlays[Path.GetFullPath(path)] = text;
            }

            if (_solution is null)
            {
                return null;
            }

            Solution? updated = WithText(_solution, path, text is null ? ReadDisk(path) : SourceText.From(text));
            if (updated is null)
            {
                return null;
            }

            _solution = updated;
            return ++_version;
        }
    }

    /// <summary>Applies C# files that changed on disk (created, changed or deleted). Returns the new version, or null when nothing changed.</summary>
    public int? ApplyDiskChanges(IEnumerable<(string Path, string Type)> changes)
    {
        lock (_gate)
        {
            if (_solution is null || _workspace is null)
            {
                return null;
            }

            Solution solution = _solution;
            foreach ((string path, string type) in changes)
            {
                string full = Path.GetFullPath(path);
                if (_overlays.ContainsKey(full))
                {
                    continue;
                }

                ImmutableArray<DocumentId> ids = solution.GetDocumentIdsWithFilePath(full);
                if (type == "deleted")
                {
                    solution = ids.Length == 0 ? solution : solution.RemoveDocuments(ids);
                }
                else if (ids.Length > 0)
                {
                    solution = WithText(solution, full, ReadDisk(full)) ?? solution;
                }
                else if (type == "created" && OwningProject(solution, full) is { } project && ReadDisk(full) is { } created)
                {
                    solution = solution.AddDocument(DocumentId.CreateNewId(project.Id), Path.GetFileName(full), created, filePath: full);
                }
            }

            if (ReferenceEquals(solution, _solution))
            {
                return null;
            }

            _solution = solution;
            return ++_version;
        }
    }

    /// <summary>What a changed path means: a rule file (or baseline, dismissals), a project file (reload), a C# file, or nothing.</summary>
    public static ChangeKind Classify(string path)
    {
        string p = path.Replace('\\', '/');
        if (p.EndsWith("/project.assets.json", StringComparison.OrdinalIgnoreCase))
        {
            return ChangeKind.Project; // a restore finished: rule packs (and references) may have come, gone or changed version
        }

        if (p.Contains("/bin/", StringComparison.OrdinalIgnoreCase) || p.Contains("/obj/", StringComparison.OrdinalIgnoreCase) || p.Contains("/.git/", StringComparison.OrdinalIgnoreCase))
        {
            return ChangeKind.Ignored;
        }

        if (RuleLoader.IsRuleFile(p) || BaselineFile.IsBaselineFile(p) || DismissalFile.IsDismissalFile(p))
        {
            return ChangeKind.Rules;
        }

        string extension = Path.GetExtension(p).ToLowerInvariant();
        return extension switch
        {
            ".cs" => ChangeKind.Source,
            ".csproj" or ".props" or ".targets" or ".sln" or ".slnx" or ".slnf" => ChangeKind.Project,
            _ when Path.GetFileName(p).Equals("global.json", StringComparison.OrdinalIgnoreCase) => ChangeKind.Project,
            _ => ChangeKind.Ignored,
        };
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _workspace?.Dispose();
            _workspace = null;
        }
    }

    private Solution ApplyOverlays(Solution solution)
    {
        foreach (KeyValuePair<string, string> overlay in _overlays)
        {
            solution = WithText(solution, overlay.Key, SourceText.From(overlay.Value)) ?? solution;
        }

        return solution;
    }

    private static Solution? WithText(Solution solution, string path, SourceText? text)
    {
        if (text is null)
        {
            return null;
        }

        IReadOnlyList<DocumentId> ids = solution.GetDocumentIdsWithFilePath(Path.GetFullPath(path));
        if (ids.Count == 0)
        {
            return null;
        }

        foreach (DocumentId id in ids)
        {
            solution = solution.WithDocumentText(id, text);
        }

        return solution;
    }

    private Project? OwningProject(Solution solution, string file) =>
        _workspace!.ProjectsIn(solution)
            .Where(p => p.FilePath is not null && file.StartsWith(Path.GetDirectoryName(p.FilePath)! + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.FilePath!.Length)
            .FirstOrDefault();

    /// <summary>The file with its encoding, so a fix writes it back with (or without) the BOM it had.</summary>
    private static SourceText? ReadDisk(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using FileStream stream = File.OpenRead(path);
            return SourceText.From(stream);
        }
        catch (IOException)
        {
            return null;
        }
    }
}
