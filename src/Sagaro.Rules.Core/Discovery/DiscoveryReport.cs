using System.Text;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>Formats suggestions for the CLI: the plain answer first, then the evidence and the rule to accept.</summary>
public static class DiscoveryReport
{
    /// <summary>Placeholder id in a previewed rule; the real id is picked when the rule is written.</summary>
    public const string PreviewRuleId = "SRxxxx";

    private const string Empty = "Sagaro Rules found no new rules to suggest.\n";

    /// <summary>Plain text for a terminal. Paths are shown relative to <paramref name="relativeTo"/> when under it.</summary>
    public static string ToText(IReadOnlyList<Suggestion> suggestions, string? relativeTo = null)
    {
        if (suggestions.Count == 0)
        {
            return Empty;
        }

        StringBuilder sb = new();
        sb.Append(Headline(suggestions.Count)).Append("\n\n");
        for (int i = 0; i < suggestions.Count; i++)
        {
            Suggestion s = suggestions[i];
            if (i > 0)
            {
                sb.Append('\n');
            }

            sb.Append(i + 1).Append(". ").Append(s.Title).Append("  (").Append(KindLabel(s.Kind)).Append(")\n");
            sb.Append("   ").Append(s.Explanation).Append('\n');
            foreach (NullabilityGap gap in s.NullabilityGaps)
            {
                sb.Append("   fix: add ").Append(gap.AttributeText).Append(" to ").Append(gap.Target).Append('\n');
            }

            sb.Append("   id: ").Append(s.Id).Append('\n');
            sb.Append("   evidence: ").Append(s.Evidence.Summary).Append('\n');
            foreach (SuggestionLocation l in s.Evidence.Locations)
            {
                sb.Append("     ").Append(Position(l, relativeTo)).Append("  ").Append(l.Snippet).Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary>Markdown (e.g. for a PR comment or a file): each suggestion with collapsible evidence and the YAML to accept.</summary>
    public static string ToMarkdown(IReadOnlyList<Suggestion> suggestions, string? relativeTo = null)
    {
        StringBuilder sb = new("# Sagaro Rules discovery\n\n");
        if (suggestions.Count == 0)
        {
            return sb.Append(Empty).ToString();
        }

        sb.Append(Headline(suggestions.Count)).Append('\n');
        for (int i = 0; i < suggestions.Count; i++)
        {
            Suggestion s = suggestions[i];
            sb.Append("\n### ").Append(i + 1).Append(". ").Append(s.Title).Append("\n\n");
            sb.Append(s.Explanation).Append("\n\n");
            foreach (NullabilityGap gap in s.NullabilityGaps)
            {
                sb.Append("Fix: add `").Append(gap.AttributeText).Append("` to ").Append(gap.Target).Append(".\n\n");
            }

            sb.Append("<details><summary>Evidence: ").Append(Escape(s.Evidence.Summary)).Append("</summary>\n\n");
            foreach (SuggestionLocation l in s.Evidence.Locations)
            {
                sb.Append("- `").Append(Position(l, relativeTo)).Append("` `").Append(l.Snippet.Replace('`', '\'')).Append("`\n");
            }

            sb.Append("\n</details>\n\n");
            sb.Append(KindLabel(s.Kind)).Append(", id `").Append(s.Id).Append("`\n");
            if (s.Draft is { } draft)
            {
                sb.Append("\n```yaml\n").Append(RuleFileWriter.Render(PreviewRuleId, draft)).Append("```\n");
            }
        }

        return sb.ToString();
    }

    private static string Headline(int count) => count == 1 ? "Sagaro Rules found 1 suggestion." : $"Sagaro Rules found {count} suggestions.";

    private static string KindLabel(SuggestionKind kind) => SuggestionFingerprint.Slug(kind).Replace('-', ' ');

    private static string Position(SuggestionLocation location, string? relativeTo) =>
        $"{RelativePath(location.FilePath, relativeTo)}:{location.Line}:{location.Column}";

    private static string RelativePath(string path, string? relativeTo)
    {
        string p = path.Replace('\\', '/');
        if (relativeTo is not null)
        {
            string root = relativeTo.Replace('\\', '/').TrimEnd('/') + "/";
            if (p.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return p.Substring(root.Length);
            }
        }

        return p;
    }

    private static string Escape(string text) => text.Replace("<", "&lt;").Replace(">", "&gt;");
}
