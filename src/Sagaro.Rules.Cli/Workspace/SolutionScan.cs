using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// Runs each project's rules over its documents, the way the analyzer would. A file shared by several projects (or
/// target frameworks) is analyzed once, in the first project; generated files are skipped like the analyzer skips them.
/// </summary>
internal static class SolutionScan
{
    public static async IAsyncEnumerable<DocumentFindings> RunAsync(
        IReadOnlyList<Project> projects,
        Func<Project, CompiledRuleSet> rulesFor,
        [EnumeratorCancellation] CancellationToken cancellationToken,
        Func<string, bool>? include = null)
    {
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (Project project in projects)
        {
            CompiledRuleSet rules = rulesFor(project);
            if (rules.Rules.IsEmpty)
            {
                continue;
            }

            foreach (Document document in project.Documents.OrderBy(d => d.FilePath, StringComparer.OrdinalIgnoreCase))
            {
                if (document.FilePath is not { } path || IsGenerated(path) || (include is not null && !include(path)) || !seen.Add(path))
                {
                    continue;
                }

                SemanticModel? model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
                if (model is null)
                {
                    continue;
                }

                ImmutableArray<RuleFinding> findings = RuleEvaluator.Analyze(rules, model.SyntaxTree, model, project.AssemblyName, path, cancellationToken);
                yield return new DocumentFindings(project, document, findings);
            }
        }
    }

    public static bool IsGenerated(string path)
    {
        string p = path.Replace('\\', '/');
        return p.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith(".designer.cs", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase);
    }
}
