namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>What this server supports.</summary>
internal sealed class ServerCapabilities
{
    /// <summary>Request methods.</summary>
    public List<string> Methods { get; set; } = [];

    /// <summary>Notifications in either direction.</summary>
    public List<string> Notifications { get; set; } = [];

    /// <summary>previewMatches takes a whole rule draft (scope applies).</summary>
    public bool PreviewRuleDrafts { get; set; } = true;
}
