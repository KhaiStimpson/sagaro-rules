namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>sagaro/workspaceLoaded (server → client). Always sent once per load; Error is set when the load failed.</summary>
internal sealed class WorkspaceLoadedParams
{
    public string Workspace { get; set; } = "";

    public int ProjectCount { get; set; }

    public int DocumentCount { get; set; }

    public long LoadMs { get; set; }

    public List<WorkspaceDiagnosticDto> Diagnostics { get; set; } = [];

    /// <summary>Why the load failed; requests then fail with this message.</summary>
    public string? Error { get; set; }

    /// <summary>Projects that didn't load fully (not restored or built), by path.</summary>
    public List<string>? ProjectsNotLoaded { get; set; }
}
