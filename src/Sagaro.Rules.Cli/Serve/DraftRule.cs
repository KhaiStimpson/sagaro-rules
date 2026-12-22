using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Serve;

/// <summary>
/// A rule draft as the engine sees it: rendered to a rule file at an in-memory path (repo or project layer, so scope
/// globs resolve the same as after saving), parsed and compiled. Problems carry the draft field they're in.
/// </summary>
internal sealed class DraftRule(RuleFile file, Rule? rule, CompiledRuleSet rules, IReadOnlyList<ProtocolError> errors, IReadOnlyList<ProtocolError> warnings)
{
    /// <summary>The id a draft without one is previewed and validated as (never written).</summary>
    public const string PreviewId = "SR4999";

    public RuleFile File { get; } = file;

    /// <summary>The parsed rule (null when the draft has no id after all).</summary>
    public Rule? Rule { get; } = rule;

    /// <summary>Just this rule, compiled (empty when it can't run).</summary>
    public CompiledRuleSet Rules { get; } = rules;

    public IReadOnlyList<ProtocolError> Errors { get; } = errors;

    public IReadOnlyList<ProtocolError> Warnings { get; } = warnings;

    public static DraftRule Create(RuleDraftDto draft, string baseDirectory)
    {
        string id = RuleIds.IsRuleId(draft.Id) ? RuleIds.Normalize(draft.Id) : PreviewId;
        string path = Path.Combine(SagaroRoot.RulesFolder(baseDirectory), id + "-draft.yaml");
        string yaml = ProtocolMapper.ToYaml(draft, id);
        RuleFile file = new(path, yaml);
        CompiledRuleSet rules = CompiledRuleSet.Create([file]);
        List<ProtocolError> errors = [];
        List<ProtocolError> warnings = [];
        foreach (RuleLoadError problem in rules.Errors)
        {
            // On its own, an override of a pack's rule overrides nothing. Whether a pack has the id is checked when it is written.
            if (problem.IsWarning && RuleIds.IsInPackPool(id) && ProtocolMapper.ToError(problem, yaml).Field == "id")
            {
                continue;
            }

            (problem.IsWarning ? warnings : errors).Add(ProtocolMapper.ToError(problem, yaml));
        }

        if (!string.IsNullOrWhiteSpace(draft.Id) && !RuleIds.IsRuleId(draft.Id))
        {
            errors.Add(new ProtocolError { Field = "id", Message = $"'{draft.Id}' can't be a rule id. Use {RuleIds.PoolFirstId} to {RuleIds.PoolLastId}, or leave it empty for the next free one." });
        }

        return new DraftRule(file, RuleParser.Parse(path, yaml).Rule, rules, errors, warnings);
    }

    /// <summary>A pattern (and optional replacement) as a draft.</summary>
    public static RuleDraftDto FromPattern(string pattern, string? replace) => new() { Title = "Preview", Match = pattern, Replace = replace };
}
