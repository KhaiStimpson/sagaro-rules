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
