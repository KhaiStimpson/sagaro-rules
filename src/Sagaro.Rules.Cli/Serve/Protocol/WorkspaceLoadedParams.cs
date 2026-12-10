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

    /// <summary>Protocol 2: the user store's folder and this repo's key in it, when the store is on.</summary>
    public StoreInfoDto? Store { get; set; }
}

/// <summary>Protocol 2: where the user store is, and the key this repo's store rules are under.</summary>
internal sealed class StoreInfoDto
{
    public string Home { get; set; } = "";

    public string RepoKey { get; set; } = "";

    public string RepoRoot { get; set; } = "";
}
