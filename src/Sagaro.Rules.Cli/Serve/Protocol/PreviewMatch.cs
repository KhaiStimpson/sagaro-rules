namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>One match.</summary>
internal sealed class PreviewMatch
{
    public string Path { get; set; } = "";

    /// <summary>The project's assembly name.</summary>
    public string Project { get; set; } = "";

    public RangeDto Range { get; set; } = new();

    /// <summary>The matched code.</summary>
    public string Text { get; set; } = "";

    /// <summary>The whole first line, for context.</summary>
    public string LineText { get; set; } = "";

    /// <summary>The code that replaces it, for a replace rule.</summary>
    public string? Replacement { get; set; }

    /// <summary>Placeholder name → bound code.</summary>
    public Dictionary<string, string>? Bindings { get; set; }
}
