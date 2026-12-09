namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>One reading of an ambiguous pair.</summary>
internal sealed class AmbiguityOption
{
    public string Label { get; set; } = "";

    public RuleDraftDto Draft { get; set; } = new();

    public List<InferredPlaceholder> Placeholders { get; set; } = [];
}
