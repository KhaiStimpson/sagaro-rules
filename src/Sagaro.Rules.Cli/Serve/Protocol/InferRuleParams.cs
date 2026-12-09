namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ inferRule: before/after snippets, optionally where they are (names and types then come from that code).</summary>
internal sealed class InferRuleParams
{
    public string Before { get; set; } = "";

    public string After { get; set; } = "";

    public InferenceContextDto? Context { get; set; }
}
