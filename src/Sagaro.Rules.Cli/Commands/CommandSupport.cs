using System.CommandLine;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>Options and steps the commands share: the solution path, <c>--format</c>, and loading with a progress line.</summary>
internal static class CommandSupport
{
    public static Argument<string?> PathArgument() => new("path")
    {
        Description = "A .sln, .slnx, .slnf or .csproj, or a folder holding one (default: the current folder).",
        Arity = ArgumentArity.ZeroOrOne,
    };

    public static Option<string> FormatOption(params string[] formats)
    {
        Option<string> option = new("--format")
        {
            Description = "Output format: " + string.Join(", ", formats) + ".",
            DefaultValueFactory = _ => formats[0],
        };
        option.AcceptOnlyFromAmong(formats);
        return option;
    }

    /// <summary><c>--layer</c>: <c>repo</c> (the default), <c>project</c>, <c>global</c>, <c>user-repo</c> or <c>user-project</c>.</summary>
    public static Option<string> LayerOption(string description, string defaultLayer = "repo")
    {
        Option<string> option = new("--layer") { Description = description, DefaultValueFactory = _ => defaultLayer };
        option.AcceptOnlyFromAmong("repo", "project", "global", "user-repo", "user-project");
        return option;
    }

    public static RuleLayer ParseLayer(string? name) => RuleLayers.TryParse(name, out RuleLayer layer) ? layer : RuleLayer.Repo;

    /// <summary>A path as people read it: repo-relative for repo files, <c>user store: repos/.../x.yaml</c> for store files.</summary>
    public static string Describe(LoadedWorkspace workspace, string path, RuleLayer layer) =>
        RuleLayers.IsStore(layer) ? "user store: " + StoreRelative(workspace, path) : RepoPath.Relative(workspace.Root, path);

    /// <summary>A store file's path relative to the store folder (forward slashes).</summary>
    public static string StoreRelative(LoadedWorkspace workspace, string path) =>
        workspace.Rules.Store is { } store ? Path.GetRelativePath(store.Home, path).Replace('\\', '/') : path;

    /// <summary>Loads the workspace, writing progress and partial-load warnings to stderr; null (with the message written) on failure.</summary>
    public static async Task<(LoadedWorkspace? Workspace, int ExitCode)> LoadAsync(CliEnvironment env, string? path, CancellationToken cancellationToken)
    {
        TargetResolution target = TargetResolver.Resolve(path, env.CurrentDirectory);
        if (target.Path is null)
        {
            await env.Error.WriteLineAsync(target.Error).ConfigureAwait(false);
            return (null, ExitCodes.UsageError);
        }

        await env.Error.WriteLineAsync($"Loading {Path.GetFileName(target.Path)}...").ConfigureAwait(false);
        WorkspaceLoadResult result = await WorkspaceLoader.LoadPathAsync(target.Path, progress: null, cancellationToken).ConfigureAwait(false);
        if (result.Workspace is not { } workspace)
        {
            await env.Error.WriteLineAsync(result.Error).ConfigureAwait(false);
            return (null, result.ExitCode);
        }

        if (WorkspaceLoader.DescribeNotLoaded(workspace) is { } notLoaded)
        {
            await env.Error.WriteLineAsync("Warning: " + notLoaded).ConfigureAwait(false);
        }

        workspace.Rules = RuleSources.For(env.Store, workspace.Root);
        return (workspace, ExitCodes.Ok);
    }
}
