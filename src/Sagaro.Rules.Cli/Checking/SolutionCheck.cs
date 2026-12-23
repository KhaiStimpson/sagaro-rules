using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Cli.Baselines;
using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Baselines;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Checking;

/// <summary>
/// The rules' findings the way the analyzer reports them (repo and user store rules, baselined and suppressed findings left out): what
/// <c>check</c>, the MCP <c>check</c> tool and Claude's hooks run.
/// </summary>
internal static class SolutionCheck
{
    /// <summary>The findings in <paramref name="solution"/> (only changed lines or files when <paramref name="changes"/> is given), baselines applied.</summary>
    public static async Task<CheckReport> RunAsync(LoadedWorkspace workspace, Solution solution, ChangedLines? changes, bool wholeFiles, CancellationToken cancellationToken)
    {
        BaselineSet baselines = BaselineService.Load(workspace);
        List<CheckFinding> findings = [];
        HashSet<string> warnings = new(StringComparer.Ordinal);
        int baselined = 0;
        int files = 0;
        IReadOnlyList<Project> projects = workspace.ProjectsIn(solution);
        foreach (Project project in projects)
        {
            foreach (RuleShadowing shadowing in workspace.Rules.Load(project).Shadowed.Where(s => s.Kind == RuleShadowKind.SameId))
            {
                warnings.Add($"{shadowing.By.Id} in {RepoPath.Relative(workspace.Root, shadowing.By.Path)} shadows your store rule {shadowing.Shadowed.FileName}, so the store rule never runs in this repo. Give one of them another id.");
            }
        }

        await foreach (DocumentFindings scanned in SolutionScan.RunAsync(projects, workspace.Rules.For, cancellationToken, include: changes is null ? null : changes.Contains))
        {
            files++;
            ImmutableHashSet<RuleFinding> hidden = baselines.Baselined(scanned.Findings, scanned.Document.FilePath);
            foreach (RuleFinding finding in scanned.Findings.Where(f => !scanned.Suppressed.Contains(f)))
            {
                if (hidden.Contains(finding))
                {
                    baselined++;
                    continue;
                }

                LinePosition start = finding.Location.GetLineSpan().StartLinePosition;
                string path = scanned.Document.FilePath!;
                if (changes is not null && !wholeFiles && !changes.Contains(path, start.Line + 1))
                {
                    continue;
                }

                findings.Add(new CheckFinding(path, start.Line + 1, start.Character + 1, Severity(finding.Rule), finding.Rule.Id, finding.DisplayMessage, finding.Rule.Layer, finding.Rule.Path, finding.Replacement));
            }
        }

        return new CheckReport([.. findings.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Line).ThenBy(f => f.Column)], files, baselined, [.. warnings.Order(StringComparer.Ordinal)]);
    }

    private static string Severity(Rule rule) => rule.DiagnosticSeverity switch
    {
        DiagnosticSeverity.Error => "error",
        DiagnosticSeverity.Info => "info",
        DiagnosticSeverity.Hidden => "hidden",
        _ => "warning",
    };
}
