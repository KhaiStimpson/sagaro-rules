namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ initialize: the workspace to load and how the client works.</summary>
internal sealed class InitializeParams
{
    /// <summary>A .sln/.slnx/.slnf/.csproj, or a folder holding one.</summary>
    public string Workspace { get; set; } = "";

    /// <summary>vscode | vs | cli.</summary>
    public string ClientName { get; set; } = "";

    /// <summary>The protocol version the client speaks (1 or 2; 2 sees the user store's layers).</summary>
    public int ProtocolVersion { get; set; }

    /// <summary>True: the server watches the file system itself (VS). False: the client forwards changes (VS Code).</summary>
    public bool WatchFiles { get; set; }

    /// <summary>Compile every project in the background after loading (default true).</summary>
    public bool? WarmUp { get; set; }
}

/// <summary>← initialize: answered at once; the load continues in the background (see sagaro/workspaceLoaded).</summary>
internal sealed class InitializeResult
{
    public int ProtocolVersion { get; set; } = 1;

    public string ServerVersion { get; set; } = "";

    public string MsBuildVersion { get; set; } = "";

    public string RoslynVersion { get; set; } = "";

    public ServerCapabilities Capabilities { get; set; } = new();
}

/// <summary>What this server supports.</summary>
internal sealed class ServerCapabilities
{
    /// <summary>Request methods.</summary>
    public List<string> Methods { get; set; } = [];

    /// <summary>Notifications in either direction.</summary>
    public List<string> Notifications { get; set; } = [];

    /// <summary>previewMatches takes a whole rule draft (scope applies).</summary>
    public bool PreviewRuleDrafts { get; set; } = true;

    /// <summary>
    /// Protocol 2: the layers createRule accepts, lowest precedence first: global, userRepo, userProject (only when the
    /// user store is on), repo, project. A v1 client sees only repo and project rules.
    /// </summary>
    public List<string>? Layers { get; set; }

    /// <summary>Protocol 2: the user store is on (listRules includes its rules; createRule takes its layers).</summary>
    public bool StoreLayers { get; set; }
}

/// <summary>sagaro/progress (server → client).</summary>
internal sealed class ProgressParams
{
    /// <summary>load | warmUp | preview | discover.</summary>
    public string Stage { get; set; } = "";

    public string Message { get; set; } = "";

    public int? Done { get; set; }

    public int? Total { get; set; }
}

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

/// <summary>A load warning or failure, as MSBuildWorkspace reports it.</summary>
internal sealed class WorkspaceDiagnosticDto
{
    /// <summary>failure | warning.</summary>
    public string Kind { get; set; } = "";

    public string Message { get; set; } = "";

    public string? Path { get; set; }
}

/// <summary>sagaro/solutionChanged (server → client): the snapshot changed.</summary>
internal sealed class SolutionChangedParams
{
    /// <summary>Increases with every change; previews report the version they ran on.</summary>
    public int Version { get; set; }

    public List<string> Paths { get; set; } = [];

    /// <summary>didChange | fileChanged | projectReloaded | refresh.</summary>
    public string Reason { get; set; } = "";
}

/// <summary>sagaro/rulesChanged (server → client): rule files changed on disk.</summary>
internal sealed class RulesChangedParams
{
    public List<string> Paths { get; set; } = [];
}

/// <summary>sagaro/didChange (client → server): an unsaved buffer's text, or null when it is closed or saved.</summary>
internal sealed class DidChangeParams
{
    public string Path { get; set; } = "";

    public string? Text { get; set; }
}

/// <summary>sagaro/didChangeWatchedFiles (client → server): files changed on disk.</summary>
internal sealed class DidChangeWatchedFilesParams
{
    public List<FileChange> Changes { get; set; } = [];
}

/// <summary>One changed file.</summary>
internal sealed class FileChange
{
    public string Path { get; set; } = "";

    /// <summary>created | changed | deleted (LSP's 1 | 2 | 3 are accepted too).</summary>
    public string Type { get; set; } = "changed";
}

/// <summary>← listProjects: the projects the server analyzes (analyzer-only projects left out), by name.</summary>
internal sealed class ListProjectsResult
{
    public List<ProjectInfoDto> Projects { get; set; } = [];
}

/// <summary>One analyzed project.</summary>
internal sealed class ProjectInfoDto
{
    /// <summary>The assembly name (what scope.projects globs match).</summary>
    public string Name { get; set; } = "";

    /// <summary>The absolute csproj path.</summary>
    public string Path { get; set; } = "";
}
