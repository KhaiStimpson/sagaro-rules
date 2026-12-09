namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← listRules.</summary>
internal sealed class ListRulesResult
{
    public List<RuleSummary> Rules { get; set; } = [];

    public List<RuleFileError> Errors { get; set; } = [];
}
