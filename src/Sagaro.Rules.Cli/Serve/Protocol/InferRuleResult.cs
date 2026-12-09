namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← inferRule.</summary>
internal sealed class InferRuleResult
{
    public RuleDraftDto Draft { get; set; } = new();

    public List<InferredPlaceholder> Placeholders { get; set; } = [];

    public List<AmbiguityDto> Ambiguities { get; set; } = [];

    public List<ProtocolError> Errors { get; set; } = [];

    public List<string>? Notes { get; set; }
}
