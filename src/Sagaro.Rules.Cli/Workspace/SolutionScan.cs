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

            List<(Document Document, ImmutableArray<RuleFinding> Findings)> scanned = [];
            Compilation? compilation = null;
            foreach (Document document in project.Documents.OrderBy(d => d.FilePath, StringComparer.OrdinalIgnoreCase))
            {
                if (document.FilePath is not { } path || IsGenerated(path) || (include is not null && !include(path)) || !seen.Add(path))
                {
                    continue;
                }

                SemanticModel? model = await document.GetSemanticModelAsync(cancellationToken);
                if (model is null)
                {
                    continue;
                }

                ImmutableArray<RuleFinding> findings = RuleEvaluator.Analyze(rules, model.SyntaxTree, model, project.AssemblyName, path, cancellationToken);
                scanned.Add((document, findings));
                compilation = model.Compilation;
            }

            if (compilation is null)
            {
                continue;
            }

            // Once per project: Roslyn reads every global suppression again on each call.
            ImmutableHashSet<RuleFinding> suppressed = Suppressions.In([.. scanned.SelectMany(s => s.Findings)], compilation);
            foreach ((Document document, ImmutableArray<RuleFinding> findings) in scanned)
            {
                yield return new DocumentFindings(project, document, findings, suppressed);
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
