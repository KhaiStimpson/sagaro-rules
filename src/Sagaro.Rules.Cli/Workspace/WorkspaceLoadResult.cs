namespace Sagaro.Rules.Cli.Workspace;

/// <summary>A loaded workspace, or why loading failed (a usage problem or a load failure, see <see cref="ExitCode"/>).</summary>
internal sealed record WorkspaceLoadResult(LoadedWorkspace? Workspace, string? Error, int ExitCode)
{
    public static WorkspaceLoadResult Success(LoadedWorkspace workspace) => new(workspace, null, ExitCodes.Ok);

    public static WorkspaceLoadResult Failure(string error, int exitCode) => new(null, error, exitCode);
}
