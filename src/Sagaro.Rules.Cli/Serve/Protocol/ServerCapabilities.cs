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

    /// <summary>
    /// Protocol 2: the layers createRule accepts, lowest precedence first: global, userRepo, userProject (only when the
    /// user store is on), repo, project. A v1 client sees only repo and project rules.
    /// </summary>
    public List<string>? Layers { get; set; }

    /// <summary>Protocol 2: the user store is on (listRules includes its rules; createRule takes its layers).</summary>
    public bool StoreLayers { get; set; }
}
