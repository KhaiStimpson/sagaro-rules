namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>sagaro/solutionChanged (server → client): the snapshot changed.</summary>
internal sealed class SolutionChangedParams
{
    /// <summary>Increases with every change; previews report the version they ran on.</summary>
    public int Version { get; set; }

    public List<string> Paths { get; set; } = [];

    /// <summary>didChange | fileChanged | projectReloaded | refresh.</summary>
    public string Reason { get; set; } = "";
}
