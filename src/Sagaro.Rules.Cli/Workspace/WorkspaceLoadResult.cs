namespace Sagaro.Rules.Cli.Workspace;

/// <summary>A loaded workspace, or why loading failed (a usage problem or a load failure, see <see cref="ExitCode"/>).</summary>
internal sealed class WorkspaceLoadResult
{
    private WorkspaceLoadResult(LoadedWorkspace? workspace, string? error, int exitCode)
    {
        Workspace = workspace;
        Error = error;
        ExitCode = exitCode;
    }

    public LoadedWorkspace? Workspace { get; }

    public string? Error { get; }

    public int ExitCode { get; }

    public static WorkspaceLoadResult Success(LoadedWorkspace workspace) => new(workspace, null, ExitCodes.Ok);

    public static WorkspaceLoadResult Failure(string error, int exitCode) => new(null, error, exitCode);
}
