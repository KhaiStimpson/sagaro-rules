using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>
/// The rules a project runs, compiled once and indexed by pattern root (kind + key name) so a syntax node only
/// meets the patterns that could match it. Built from a <see cref="RuleLoadResult"/>; <see cref="Errors"/> holds the
/// load problems plus anything wrong with a pattern, so every host reports the same SR9999s.
/// </summary>
public sealed class CompiledRuleSet
{
    private CompiledRuleSet(ImmutableArray<CompiledRule> rules, ImmutableArray<RuleLoadError> errors)
    {
        Rules = rules;
        Errors = errors;
        Index = rules
            .Where(r => r.Pattern is not null)
            .GroupBy(r => (r.Pattern!.Kind, r.Pattern.KeyName))
            .ToDictionary(g => g.Key, g => g.ToImmutableArray());
        RequireRules = rules.Where(r => r.Rule.Kind == RuleKind.Require).ToImmutableArray();
        ForbidRules = rules.Where(r => r.Rule.Kind == RuleKind.Forbid).ToImmutableArray();
        HasObjectCreationPatterns = Index.Keys.Any(k => k.Kind == PatternRootKind.ObjectCreation);
        HasStatementPatterns = Index.Keys.Any(k => k.Kind == PatternRootKind.Statement);
        HasAttributePatterns = Index.Keys.Any(k => k.Kind == PatternRootKind.Attribute);
    }

    public static CompiledRuleSet Empty { get; } = new(ImmutableArray<CompiledRule>.Empty, ImmutableArray<RuleLoadError>.Empty);

    public ImmutableArray<CompiledRule> Rules { get; }

    /// <summary>Every problem (load and compile), each reported as SR9999. Warnings don't stop their rule.</summary>
    public ImmutableArray<RuleLoadError> Errors { get; }

    internal IReadOnlyDictionary<(PatternRootKind Kind, string KeyName), ImmutableArray<CompiledRule>> Index { get; }

    internal ImmutableArray<CompiledRule> RequireRules { get; }

    internal ImmutableArray<CompiledRule> ForbidRules { get; }

    internal bool HasObjectCreationPatterns { get; }

    internal bool HasStatementPatterns { get; }

    internal bool HasAttributePatterns { get; }

    public static CompiledRuleSet Create(IEnumerable<RuleFile> files) => Create(RuleLoader.Load(files));

    /// <summary>
    /// Problems that depend on the project: a placeholder type (<c>$task:System.Threading.Tasks.Task$</c>) that doesn't
    /// resolve in <paramref name="compilation"/>, once per rule that runs in it. Reported as SR9999 like <see cref="Errors"/>;
    /// such a rule never fires in that project.
    /// </summary>
    public ImmutableArray<RuleLoadError> ErrorsIn(Compilation compilation)
    {
        ImmutableArray<RuleLoadError>.Builder errors = ImmutableArray.CreateBuilder<RuleLoadError>();
        foreach (CompiledRule rule in Rules)
        {
            if (rule.Pattern is not { } pattern || !rule.Scope.AppliesToProject(compilation.AssemblyName))
            {
                continue;
            }

            foreach ((_, string? problem) in pattern.ConstraintsIn(compilation).Values)
            {
                if (problem is not null)
                {
                    errors.Add(Error(rule.Rule, "match", problem));
                }
            }
        }

        return errors.ToImmutable();
    }

    internal static CompiledRuleSet FromCompiled(IEnumerable<CompiledRule> rules) => new(rules.ToImmutableArray(), ImmutableArray<RuleLoadError>.Empty);

    public static CompiledRuleSet Create(RuleLoadResult loaded)
    {
        ImmutableArray<CompiledRule>.Builder rules = ImmutableArray.CreateBuilder<CompiledRule>();
        ImmutableArray<RuleLoadError>.Builder errors = ImmutableArray.CreateBuilder<RuleLoadError>();
        errors.AddRange(loaded.Errors);
        foreach (Rule rule in loaded.Rules)
        {
            if (Compile(rule, errors) is { } compiled)
            {
                rules.Add(compiled);
            }
        }

        return new CompiledRuleSet(rules.ToImmutable(), errors.ToImmutable());
    }

    /// <summary>Compiles one rule; null (with the reasons in <paramref name="errors"/>) when it can't run.</summary>
    internal static CompiledRule? Compile(Rule rule, ICollection<RuleLoadError> errors)
    {
        if (rule.Kind != RuleKind.Match)
        {
            // require / forbid: checked by RequireCheck / ForbidCheck, no pattern.
            return new CompiledRule(rule, null, CompiledScope.Create(rule));
        }

        int before = errors.Count;
        PatternCompileResult compiled = CompiledPattern.Compile(rule);
        if (compiled.Error is not null)
        {
            errors.Add(Error(rule, "match", compiled.Error));
        }

        HashSet<string> bound = new(PlaceholderCode.Create(rule.Match).Placeholders.Select(m => m.Groups[1].Value), StringComparer.Ordinal);
        if (rule.Replace is { } replace)
        {
            CheckPlaceholders(rule, "replace", replace, bound, errors);
            if (string.IsNullOrWhiteSpace(replace))
            {
                errors.Add(Error(rule, "replace", "'replace' is empty. Write the code that replaces each match, e.g. $value$.IsBlank(), or remove 'replace' for a rule that only reports."));
            }
            else if (ReplaceProblem(replace, compiled.Pattern?.Kind) is { } problem)
            {
                errors.Add(Error(rule, "replace", problem));
            }
        }

        if (rule.Message is { } message)
        {
            CheckPlaceholders(rule, "message", message, bound, errors);
        }

        return errors.Count == before && compiled.Pattern is { } pattern ? new CompiledRule(rule, pattern, CompiledScope.Create(rule)) : null;
    }

    /// <summary>Why <paramref name="replace"/> can't replace a match of this kind (an expression, one statement, one attribute), or null.</summary>
    private static string? ReplaceProblem(string replace, PatternRootKind? kind)
    {
        PlaceholderCode code = PlaceholderCode.Create(replace);
        ExpressionSyntax expression = SyntaxFactory.ParseExpression(code.Code);
        switch (kind)
        {
            case PatternRootKind.Statement:
                StatementSyntax statement = SyntaxFactory.ParseStatement(code.Code);
                if (!statement.ContainsDiagnostics)
                {
                    return null;
                }

                return expression.ContainsDiagnostics
                    ? $"'replace' isn't valid C#: {CompiledPattern.DescribeFirstError(statement, code)}. Write one statement, e.g. System.ArgumentNullException.ThrowIfNull($x$);"
                    : "'replace' must be one statement, like 'match' (end it with ';'), e.g. System.ArgumentNullException.ThrowIfNull($x$);";

            case PatternRootKind.Attribute:
                return CompiledPattern.ParseAttribute(code.Code) is null
                    ? "'replace' must be one attribute in brackets, like 'match', e.g. [System.Obsolete(\"Use X instead\")]."
                    : null;

            default:
                return expression.ContainsDiagnostics
                    ? $"'replace' isn't valid C#: {CompiledPattern.DescribeFirstError(expression, code)}. "
                        + "Write the code that replaces each match, using the placeholders from 'match', e.g. $value$.IsBlank()."
                    : null;
        }
    }

    private static void CheckPlaceholders(Rule rule, string key, string template, HashSet<string> bound, ICollection<RuleLoadError> errors)
    {
        foreach (string name in CompiledPattern.PlaceholderRegex.Matches(template).Cast<Match>().Select(m => m.Groups[1].Value).Distinct())
        {
            if (bound.Contains(name))
            {
                continue;
            }

            string available = bound.Count == 0 ? "'match' has no placeholders" : "'match' binds " + string.Join(", ", bound.Select(b => "$" + b + "$"));
            errors.Add(Error(rule, key, $"'{key}' uses ${name}$, but 'match' doesn't bind it, so there's nothing to fill it with ({available}). "
                + $"Use a placeholder from 'match', or add ${name}$ to 'match'."));
        }
    }

    private static RuleLoadError Error(Rule rule, string key, string message)
    {
        Rule.KeyLocation location = rule.LocationOf(key);
        return new RuleLoadError(rule.Path, message, location.Span, location.LineSpan, isWarning: false);
    }
}
