using System.Collections.Immutable;
using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.MSBuild;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// Opens a solution or project with MSBuildWorkspace. Never restores or builds: a project that isn't restored loads
/// partly and is reported in <see cref="LoadedWorkspace.ProjectsNotLoaded"/> with the command to run.
/// </summary>
internal static class WorkspaceLoader
{
    public static async Task<WorkspaceLoadResult> LoadAsync(string? input, string currentDirectory, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        TargetResolution target = TargetResolver.Resolve(input, currentDirectory);
        if (target.Path is not { } path)
        {
            return WorkspaceLoadResult.Failure(target.Error!, ExitCodes.UsageError);
        }

        return await LoadPathAsync(path, progress, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<WorkspaceLoadResult> LoadPathAsync(string path, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        MSBuildSetup.EnsureRegistered();
        Stopwatch watch = Stopwatch.StartNew();
        MSBuildWorkspace workspace = MSBuildWorkspace.Create();
        workspace.SkipUnrecognizedProjects = true;
        List<WorkspaceDiagnostic> diagnostics = [];
        Lock gate = new();
        using IDisposable registration = workspace.RegisterWorkspaceFailedHandler(e =>
        {
            lock (gate)
            {
                diagnostics.Add(e.Diagnostic);
            }
        });

        Progress loadProgress = new(progress);
        Solution solution;
        try
        {
            if (path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            {
                Project project = await workspace.OpenProjectAsync(path, progress: loadProgress, cancellationToken: cancellationToken).ConfigureAwait(false);
                solution = project.Solution;
            }
            else
            {
                solution = await workspace.OpenSolutionAsync(path, progress: loadProgress, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or ArgumentException or InvalidDataException or UnauthorizedAccessException)
        {
            workspace.Dispose();
            return WorkspaceLoadResult.Failure($"{Path.GetFileName(path)} didn't load: {e.Message}", ExitCodes.LoadFailed);
        }

        if (!solution.Projects.Any())
        {
            string why = diagnostics.FirstOrDefault(d => d.Kind == WorkspaceDiagnosticKind.Failure)?.Message ?? "it has no C# projects";
            workspace.Dispose();
            return WorkspaceLoadResult.Failure($"{Path.GetFileName(path)} didn't load: {why}", ExitCodes.LoadFailed);
        }

        ImmutableHashSet<ProjectId> analyzerOnly = FindAnalyzerOnlyProjects(solution);
        List<string> notLoaded = [.. solution.Projects
            .Where(p => !analyzerOnly.Contains(p.Id) && p.FilePath is not null && !IsFullyLoaded(p, diagnostics))
            .Select(p => p.FilePath!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];

        string directory = Path.GetDirectoryName(path)!;
        string root = (path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ? SagaroRoot.ForProject(directory) : SagaroRoot.Find(directory)) ?? directory;
        List<string> messages = [.. diagnostics.Select(d => (d.Kind == WorkspaceDiagnosticKind.Failure ? "error: " : "warning: ") + d.Message).Distinct(StringComparer.Ordinal)];
        return WorkspaceLoadResult.Success(new LoadedWorkspace(workspace, solution, path, root, analyzerOnly, messages, notLoaded, watch.Elapsed));
    }

    /// <summary>"3 projects didn't load fully (not restored or not built): A, B and C. Run dotnet restore (or dotnet build), then try again."</summary>
    public static string? DescribeNotLoaded(LoadedWorkspace workspace)
    {
        if (workspace.ProjectsNotLoaded.Count == 0)
        {
            return null;
        }

        List<string> names = [.. workspace.ProjectsNotLoaded.Select(Path.GetFileNameWithoutExtension).OfType<string>()];
        string list = names.Count <= 5 ? string.Join(", ", names) : string.Join(", ", names.Take(5)) + $" and {names.Count - 5} more";
        return names.Count == 1
            ? $"1 project didn't load fully: {list}. Run dotnet restore (or dotnet build) and try again; results for it may be incomplete."
            : $"{names.Count} projects didn't load fully: {list}. Run dotnet restore (or dotnet build) and try again; results for them may be incomplete.";
    }

    /// <summary>Projects whose output is only used as another project's analyzer (e.g. the engine in this repo's samples).</summary>
    private static ImmutableHashSet<ProjectId> FindAnalyzerOnlyProjects(Solution solution)
    {
        HashSet<string> analyzerPaths = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> analyzerNames = new(StringComparer.OrdinalIgnoreCase);
        HashSet<ProjectId> referenced = [];
        foreach (Project project in solution.Projects)
        {
            foreach (AnalyzerReference reference in project.AnalyzerReferences)
            {
                if (reference.FullPath is { } fullPath)
                {
                    analyzerPaths.Add(Path.GetFullPath(fullPath));
                    analyzerNames.Add(Path.GetFileNameWithoutExtension(fullPath));
                }
            }

            referenced.UnionWith(project.ProjectReferences.Select(r => r.ProjectId));
        }

        // Analyzed: every project nothing else references (unless it is only an analyzer), and what those reference.
        // The rest (an analyzer project and the projects only it references, such as the engine's Core) is not analyzed.
        Queue<ProjectId> queue = new(solution.Projects
            .Where(p => !referenced.Contains(p.Id))
            .Where(p => !((p.OutputFilePath is { } output && analyzerPaths.Contains(Path.GetFullPath(output))) || analyzerNames.Contains(p.AssemblyName)))
            .Select(p => p.Id));
        HashSet<ProjectId> analyzed = [];
        while (queue.TryDequeue(out ProjectId? id))
        {
            if (analyzed.Add(id) && solution.GetProject(id) is { } project)
            {
                foreach (ProjectReference reference in project.ProjectReferences)
                {
                    queue.Enqueue(reference.ProjectId);
                }
            }
        }

        return [.. solution.ProjectIds.Where(id => !analyzed.Contains(id))];
    }

    private static bool IsFullyLoaded(Project project, List<WorkspaceDiagnostic> diagnostics)
    {
        string? directory = Path.GetDirectoryName(project.FilePath);
        if (directory is not null && !File.Exists(Path.Combine(directory, "obj", "project.assets.json")) && !Directory.Exists(Path.Combine(directory, "obj")))
        {
            return false;
        }

        return !diagnostics.Any(d => d.Kind == WorkspaceDiagnosticKind.Failure
            && project.FilePath is { } file
            && d.Message.Contains(file, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class Progress(IProgress<string>? inner) : IProgress<ProjectLoadProgress>
    {
        public void Report(ProjectLoadProgress value)
        {
            if (inner is not null && value.Operation == ProjectLoadOperation.Resolve)
            {
                string framework = value.TargetFramework is null ? "" : $" ({value.TargetFramework})";
                inner.Report($"Loaded {Path.GetFileNameWithoutExtension(value.FilePath)}{framework}");
            }
        }
    }
}
