namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← initialize: answered at once; the load continues in the background (see sagaro/workspaceLoaded).</summary>
internal sealed class InitializeResult
{
    public int ProtocolVersion { get; set; } = 1;

    public string ServerVersion { get; set; } = "";

    public string MsBuildVersion { get; set; } = "";

    public string RoslynVersion { get; set; } = "";

    public ServerCapabilities Capabilities { get; set; } = new();
}
