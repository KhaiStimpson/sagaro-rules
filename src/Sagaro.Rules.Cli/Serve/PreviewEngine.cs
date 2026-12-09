using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Matching;

namespace Sagaro.Rules.Cli.Serve;

/// <summary>
/// previewMatches: the draft runs through the real <see cref="RuleEvaluator"/> (so scope applies) over every project's
/// documents. A text pre-filter on the pattern's key name skips documents (and whole projects' compilations) that can't match.
/// </summary>
internal static class PreviewEngine
{
    public const int DefaultMaxResults = 500;

    public static async Task<PreviewMatchesResult> RunAsync(DraftRule draft, IReadOnlyList<Project> projects, int version, int maxResults, CancellationToken cancellationToken)
    {
        Stopwatch watch = Stopwatch.StartNew();
        PreviewMatchesResult result = new() { SolutionVersion = version, Errors = [.. draft.Errors] };
        if (draft.Errors.Count > 0 || draft.Rules.Rules.IsEmpty)
        {
            result.ElapsedMs = watch.ElapsedMilliseconds;
            return result;
        }

        CompiledRule rule = draft.Rules.Rules[0];
        string? keyName = rule.Pattern?.KeyName;
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> matchedProjects = new(StringComparer.Ordinal);
        foreach (Project project in projects)
        {
            if (!rule.Scope.AppliesToProject(project.AssemblyName))
            {
                continue;
            }

            foreach (Document document in project.Documents)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (document.FilePath is not { } path || SolutionScan.IsGenerated(path) || !seen.Add(path) || !rule.Scope.AppliesToFile(path))
                {
                    continue;
                }

                SourceText text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
                if (keyName is not null && !Contains(text, keyName))
                {
                    continue;
                }

                SemanticModel? model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
                if (model is null)
                {
                    continue;
                }

                foreach (RuleFinding finding in RuleEvaluator.Analyze(draft.Rules, model.SyntaxTree, model, project.AssemblyName, path, cancellationToken))
                {
                    result.TotalMatches++;
                    files.Add(path);
                    matchedProjects.Add(project.AssemblyName);
                    if (result.Matches.Count < maxResults)
                    {
                        result.Matches.Add(ToMatch(finding, rule, model, text, path, project.AssemblyName, cancellationToken));
                    }
                }
            }
        }

        result.FileCount = files.Count;
        result.ProjectCount = matchedProjects.Count;
        result.Truncated = result.Matches.Count < result.TotalMatches;
        result.ElapsedMs = watch.ElapsedMilliseconds;
        return result;
    }

    private static PreviewMatch ToMatch(RuleFinding finding, CompiledRule rule, SemanticModel model, SourceText text, string path, string project, CancellationToken cancellationToken)
    {
        TextSpan span = finding.Node.Span;
        LinePositionSpan lines = text.Lines.GetLinePositionSpan(span);
        Dictionary<string, string>? bindings = null;
        if (rule.Pattern is { } pattern && finding.Node is ExpressionSyntax expression && Matcher.TryMatch(pattern, expression, model, cancellationToken) is { } match)
        {
            bindings = match.Bindings.ToDictionary(b => b.Key, b => b.Value.ToString(), StringComparer.Ordinal);
        }

        return new PreviewMatch
        {
            Path = path,
            Project = project,
            Range = ProtocolMapper.ToRange(lines),
            Text = text.ToString(span),
            LineText = text.Lines[lines.Start.Line].ToString(),
            Replacement = finding.Replacement,
            Bindings = bindings,
        };
    }

    private static bool Contains(SourceText text, string name) => text.ToString().Contains(name, StringComparison.Ordinal);
}
