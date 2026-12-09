namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ discover.</summary>
internal sealed class DiscoverParams
{
    public bool? IncludeDismissed { get; set; }

    /// <summary>unusedWrapper | inconsistency | layerLeak | knownFootgun.</summary>
    public List<string>? Kinds { get; set; }
}
