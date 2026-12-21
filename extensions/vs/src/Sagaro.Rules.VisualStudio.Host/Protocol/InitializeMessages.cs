namespace Sagaro.Rules.VisualStudio.Host.Protocol;

/// <summary>→ initialize. Serialized camelCase.</summary>
public sealed class InitializeParams
{
    /// <summary>The solution (or folder) to load.</summary>
    public string Workspace { get; set; } = "";

    public string ClientName { get; set; } = ProtocolNames.ClientName;

    public int ProtocolVersion { get; set; } = ProtocolNames.ProtocolVersion;

    /// <summary>VS lets the server watch the disk itself (docs/design.md, section 7.1).</summary>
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

    public ServerCapabilities Capabilities { get; set; } = new();
}

/// <summary><c>initialize</c>'s <c>capabilities</c>: clients check <see cref="Methods"/> before calling a newer request.</summary>
public sealed class ServerCapabilities
{
    public List<string> Methods { get; set; } = [];

    public List<string> Notifications { get; set; } = [];

    /// <summary>Protocol 2: true when <c>listRules</c> and <c>createRule</c> include the user store's layers.</summary>
    public bool StoreLayers { get; set; }

    /// <summary>Protocol 2: the layers <c>createRule</c> accepts, lowest precedence first. Null from a v1 server.</summary>
    public List<string>? Layers { get; set; }
}
