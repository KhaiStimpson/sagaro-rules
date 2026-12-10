using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// A loaded solution or project: the solution snapshot, the repo root its <c>.sagaro/</c> lives in, and what didn't load.
/// Projects referenced only as analyzers (<c>OutputItemType="Analyzer"</c>) are loaded by MSBuildWorkspace but never analyzed.
/// </summary>
internal sealed class LoadedWorkspace : IDisposable
{
    public LoadedWorkspace(
        MSBuildWorkspace workspace,
        Solution solution,
        string targetPath,
        string root,
        ImmutableHashSet<ProjectId> analyzerOnlyProjects,
        IReadOnlyList<string> diagnostics,
        IReadOnlyList<string> projectsNotLoaded,
        TimeSpan loadTime)
    {
        Workspace = workspace;
        Solution = solution;
        TargetPath = targetPath;
        Root = root;
        AnalyzerOnlyProjects = analyzerOnlyProjects;
        Diagnostics = diagnostics;
        ProjectsNotLoaded = projectsNotLoaded;
        LoadTime = loadTime;
    }

    public MSBuildWorkspace Workspace { get; }

    /// <summary>The solution as loaded (serve swaps its own snapshots on top of this).</summary>
    public Solution Solution { get; }

    /// <summary>The .sln/.slnx/.slnf/.csproj that was opened.</summary>
    public string TargetPath { get; }

    /// <summary>The folder whose <c>.sagaro/</c> holds repo rules, baselines and dismissals (or the target's folder when there is none yet).</summary>
    public string Root { get; }

    public ImmutableHashSet<ProjectId> AnalyzerOnlyProjects { get; }

    /// <summary>Load warnings and failures, as MSBuild reported them.</summary>
    public IReadOnlyList<string> Diagnostics { get; }

    /// <summary>Projects that didn't load fully (usually: not restored or never built), by file path.</summary>
    public IReadOnlyList<string> ProjectsNotLoaded { get; }

    public TimeSpan LoadTime { get; }

    /// <summary>Where the projects' rules come from: the repo, and the user store unless it is off (set after the load).</summary>
    public RuleSources Rules { get; set; } = RuleSources.RepoOnly;

    /// <summary>The C# projects to analyze in <paramref name="solution"/>, in name order.</summary>
    public IReadOnlyList<Project> ProjectsIn(Solution solution) =>
        [.. solution.Projects
            .Where(p => p.Language == LanguageNames.CSharp && !AnalyzerOnlyProjects.Contains(p.Id))
            .OrderBy(p => p.Name, StringComparer.Ordinal)];

    public IReadOnlyList<Project> Projects => ProjectsIn(Solution);

    /// <summary><paramref name="solution"/> without the analyzer-only projects (what discovery should see).</summary>
    public Solution WithoutAnalyzerProjects(Solution solution) =>
        AnalyzerOnlyProjects.Aggregate(solution, (s, id) => s.ProjectIds.Contains(id) ? s.RemoveProject(id) : s);

    public void Dispose() => Workspace.Dispose();
}
