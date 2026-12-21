using System.Text;
using Sagaro.Rules.Cli.Checking;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Cli.Hooks;

/// <summary>A check's findings as the hooks read them (over the pipe as JSON, or from a check of their own).</summary>
internal sealed record HookReport(IReadOnlyList<HookFinding> Findings, int Baselined, IReadOnlyList<string> Warnings)
{
    private const int ListedFindings = 40;

    public static HookReport From(CheckReport report) => new(
        [.. report.Findings.Select(f => new HookFinding(f.Path, f.Line, f.Column, f.Severity, f.RuleId, f.Message, RuleLayers.ToName(f.Layer)))],
        report.Baselined,
        report.Warnings);

    /// <summary>The findings as a list for Claude, at most <see cref="ListedFindings"/>.</summary>
    public string Listing(string directory)
    {
        StringBuilder sb = new();
        foreach (HookFinding f in Findings.Take(ListedFindings))
        {
            sb.Append("- ").Append(RepoPath.Relative(directory, f.Path)).Append('(').Append(f.Line).Append(',').Append(f.Column).Append("): ")
              .Append(f.Severity).Append(' ').Append(f.RuleId).Append(": ").Append(f.Message).Append('\n');
        }

        if (Findings.Count > ListedFindings)
        {
            sb.Append("- ...and ").Append(Findings.Count - ListedFindings).Append(" more (sagaro-rules check).\n");
        }

        return sb.ToString().TrimEnd();
    }
}

internal sealed record HookFinding(string Path, int Line, int Column, string Severity, string RuleId, string Message, string Layer);
