namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A labelled rule draft to choose from.</summary>
internal sealed class DraftOption
{
    public string Label { get; set; } = "";

    public RuleDraftDto Draft { get; set; } = new();
}
