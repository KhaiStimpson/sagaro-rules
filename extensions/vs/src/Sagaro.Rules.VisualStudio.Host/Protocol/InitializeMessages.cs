namespace Sagaro.Rules.VisualStudio.Host.Protocol;

/// <summary>→ initialize. Serialized camelCase.</summary>
public sealed class InitializeParams
{
    /// <summary>The solution (or folder) to load.</summary>
    public string Workspace { get; set; } = "";

    public string ClientName { get; set; } = ProtocolNames.ClientName;

    public int ProtocolVersion { get; set; } = ProtocolNames.ProtocolVersion;

    /// <summary>VS lets the server watch the disk itself (docs/spikes/cli-serve.md).</summary>
    public bool WatchFiles { get; set; } = true;

    public static InitializeParams ForWorkspace(string workspace) => new() { Workspace = workspace };
}

/// <summary>← initialize. Answered at once; loading continues in the background.</summary>
public sealed class InitializeResult
{
    public int ProtocolVersion { get; set; }

    public string ServerVersion { get; set; } = "";

    public string MsBuildVersion { get; set; } = "";

    public string RoslynVersion { get; set; } = "";
}
