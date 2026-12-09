namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ validateRule: parse and compile a draft.</summary>
internal sealed class ValidateRuleParams
{
    public RuleDraftDto Rule { get; set; } = new();
}
