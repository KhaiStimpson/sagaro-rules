namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A rule the codebase already implies.</summary>
internal sealed class SuggestionDto
{
    public string Id { get; set; } = "";

    public string Kind { get; set; } = "";

    public string Title { get; set; } = "";

    public string Explanation { get; set; } = "";

    public int Count { get; set; }

    public List<EvidenceDto> Evidence { get; set; } = [];

    public RuleDraftDto Draft { get; set; } = new();

    public bool? Dismissed { get; set; }
}
