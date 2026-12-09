using System.CommandLine;
using Sagaro.Rules.Cli.Workspace;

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

        return (workspace, ExitCodes.Ok);
    }
}
