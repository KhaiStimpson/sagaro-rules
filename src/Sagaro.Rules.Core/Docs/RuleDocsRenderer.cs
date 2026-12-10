using System.Text;
using System.Text.RegularExpressions;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Docs;

/// <summary>
/// Renders one rule as a Markdown docs page: the plain answer (its message) first, then what it looks for, the fix,
/// examples, where it applies, the file it lives in, and how to turn it down or off. A team can publish the pages and
/// point each rule's <c>helpUrl</c> at its own page.
/// </summary>
public static class RuleDocsRenderer
{
    private static readonly Regex FenceRun = new("`{3,}", RegexOptions.CultureInvariant);

    /// <summary>The page's file name: the rule file's name with <c>.md</c>, e.g. <c>SR0002-no-datetime-now.md</c>.</summary>
    public static string PageName(Rule rule)
    {
        string name = RulePaths.FileNameWithoutExtension(rule.FileName);
        return (name.Length == 0 ? RuleIds.Normalize(rule.Id) : name) + ".md";
    }

    /// <summary>
    /// The Markdown page for <paramref name="rule"/>. The rule file's path is shown relative to <paramref name="relativeTo"/>
    /// (e.g. the repo root) when it is under it, with forward slashes.
    /// </summary>
    public static string Render(Rule rule, string? relativeTo = null)
    {
        string id = RuleIds.Normalize(rule.Id);
        string title = string.IsNullOrWhiteSpace(rule.Title) ? id : rule.Title.Trim();
        string file = DisplayPath(rule.Path, relativeTo);
        StringBuilder sb = new();

        sb.Append("# ").Append(id).Append(": ").Append(Inline(title)).Append("\n\n");
        sb.Append("**").Append(Inline(PlainAnswer(rule, title))).Append("**\n\n");
        if (!rule.Enabled)
        {
            sb.Append("> This rule is switched off (`enabled: false`), so it reports nothing. Its file may be there to switch off an inherited rule with the same id.\n\n");
        }

        AppendFacts(sb, rule, id, file);
        AppendWhat(sb, rule);
        AppendExamples(sb, rule);
        AppendScope(sb, rule);
        AppendOverrides(sb, rule, id, file);
        return sb.ToString();
    }

    /// <summary>The first line of the page: the rule's message with placeholders shown as <c>‹name›</c>, or its title.</summary>
    private static string PlainAnswer(Rule rule, string title)
    {
        string answer = string.IsNullOrWhiteSpace(rule.Message) ? title : CompiledPattern.PlaceholderRegex.Replace(rule.Message!.Trim(), m => "‹" + m.Groups[1].Value + "›");
        return answer.EndsWith(".", StringComparison.Ordinal) || answer.EndsWith("?", StringComparison.Ordinal) || answer.EndsWith("!", StringComparison.Ordinal) ? answer : answer + ".";
    }

    private static void AppendFacts(StringBuilder sb, Rule rule, string id, string file)
    {
        sb.Append("| | |\n|---|---|\n");
        sb.Append("| Id | `").Append(id).Append("` |\n");
        sb.Append("| Severity | ").Append(Cell(rule.Severity.Trim())).Append(" (the default; `.editorconfig` can change it) |\n");
        sb.Append("| Kind | ").Append(KindLabel(rule)).Append(" |\n");
        sb.Append("| Applies to | ").Append(Cell(ScopeSummary(rule.Scope))).Append(" |\n");
        sb.Append("| Rule file | `").Append(file.Replace("|", "\\|")).Append("` |\n");
        if (!string.IsNullOrWhiteSpace(rule.HelpUrl))
        {
            sb.Append("| More | <").Append(rule.HelpUrl!.Trim()).Append("> |\n");
        }

        sb.Append('\n');
    }

    private static void AppendWhat(StringBuilder sb, Rule rule)
    {
        switch (rule.Kind)
        {
            case RuleKind.Require when rule.Require is { } require:
                sb.Append("## What it checks\n\n");
                sb.Append("Every ").Append(require.On.Length == 0 ? "class or method" : Inline(require.On));
                if (!string.IsNullOrWhiteSpace(require.DerivesFrom))
                {
                    sb.Append(" deriving from `").Append(require.DerivesFrom!.Trim()).Append('`');
                }

                if (!string.IsNullOrWhiteSpace(require.WithAttribute))
                {
                    sb.Append(" marked `[").Append(AttributeName(require.WithAttribute!)).Append("]`");
                }

                sb.Append(" must carry ").Append(require.AnyAttribute.Count == 1 ? "this attribute" : "at least one of these attributes").Append(":\n\n");
                foreach (string attribute in require.AnyAttribute)
                {
                    sb.Append("- `[").Append(AttributeName(attribute)).Append("]`\n");
                }

                sb.Append('\n');
                break;
            case RuleKind.Forbid when rule.Forbid is { } forbid:
                sb.Append("## What it checks\n\n");
                sb.Append("No use of a type or member from ").Append(forbid.Namespaces.Count == 1 ? "this namespace" : "these namespaces").Append(" (or the namespaces below them):\n\n");
                foreach (string ns in forbid.Namespaces)
                {
                    sb.Append("- `").Append(ns.Trim()).Append("`\n");
                }

                sb.Append('\n');
                break;
            default:
                if (string.IsNullOrWhiteSpace(rule.Match))
                {
                    break;
                }

                sb.Append("## What it looks for\n\n");
                if (rule.Matches.Count > 1)
                {
                    sb.Append("Any of these:\n\n");
                }

                foreach (string match in rule.Matches)
                {
                    AppendCode(sb, match);
                }

                AppendPlaceholders(sb, string.Join("\n", rule.Matches));
                sb.Append("Matching follows the types, not the text: the same code written another way (with a `using`, an alias or `using static`) matches too, and a lookalike member on another type doesn't.\n\n");
                if (rule.IsReplaceRule)
                {
                    sb.Append("## The fix\n\n");
                    sb.Append("Ctrl+. on a finding offers this replacement, and *Fix All* applies it everywhere:\n\n");
                    AppendCode(sb, rule.Replace!);
                    if (rule.Usings.Count > 0)
                    {
                        sb.Append("It adds ").Append(string.Join(" and ", rule.Usings.Select(u => "`using " + u.Trim() + ";`"))).Append(" when the file doesn't have ").Append(rule.Usings.Count == 1 ? "it" : "them").Append(".\n\n");
                    }
                }
                else
                {
                    sb.Append("There is no automatic fix: the message says what to do instead.\n\n");
                }

                break;
        }
    }

    private static void AppendPlaceholders(StringBuilder sb, string match)
    {
        List<Match> placeholders = [.. CompiledPattern.PlaceholderRegex.Matches(match).Cast<Match>()
            .GroupBy(m => m.Groups[1].Value, StringComparer.Ordinal).Select(g => g.First())];
        if (placeholders.Count == 0)
        {
            return;
        }

        foreach (Match placeholder in placeholders)
        {
            sb.Append("- `").Append(placeholder.Value).Append("` is ");
            sb.Append(placeholder.Groups[2].Success ? "any `" + placeholder.Groups[2].Value.Trim() + "` expression" : "any expression");
            sb.Append(".\n");
        }

        sb.Append('\n');
    }

    private static void AppendExamples(StringBuilder sb, Rule rule)
    {
        string? bad = rule.Examples?.Bad;
        string? good = rule.Examples?.Good;
        if (string.IsNullOrWhiteSpace(bad) && string.IsNullOrWhiteSpace(good))
        {
            return;
        }

        sb.Append("## Examples\n\n");
        if (!string.IsNullOrWhiteSpace(bad))
        {
            sb.Append("Flagged:\n\n");
            AppendCode(sb, bad!);
        }

        if (!string.IsNullOrWhiteSpace(good))
        {
            sb.Append("Fine:\n\n");
            AppendCode(sb, good!);
        }

        sb.Append("The examples are also the rule's tests: `sagaro-rules test` checks that the flagged one gives exactly one finding")
            .Append(rule.IsReplaceRule ? ", the fine one none, and that fixing the flagged one gives the fine one.\n\n" : " and the fine one none.\n\n");
    }

    private static void AppendScope(StringBuilder sb, Rule rule)
    {
        sb.Append("## Where it applies\n\n");
        sb.Append("Rules in the repo root's `.sagaro/rules/` apply to every project in the repo; rules in a project's own `.sagaro/rules/` apply to that project and win over a repo rule with the same id.");
        RuleScope? scope = rule.Scope;
        if (scope is null || scope.IsEmpty)
        {
            sb.Append(" This rule has no `scope`, so it checks every C# file those projects compile.\n\n");
            return;
        }

        sb.Append(" Within that, this rule checks:\n\n");
        AppendGlobs(sb, "Files matching", scope.Include);
        AppendGlobs(sb, "Except files matching", scope.Exclude);
        AppendGlobs(sb, "Only in projects (assembly names) matching", scope.Projects);
        sb.Append("\nFile globs are relative to the folder that holds the rule's `.sagaro/` folder.\n\n");
    }

    private static void AppendGlobs(StringBuilder sb, string label, IList<string> globs)
    {
        if (globs.Count > 0)
        {
            sb.Append("- ").Append(label).Append(' ').Append(string.Join(", ", globs.Select(g => "`" + g.Trim() + "`"))).Append('\n');
        }
    }

    private static void AppendOverrides(StringBuilder sb, Rule rule, string id, string file)
    {
        sb.Append("## Turn it down or off\n\n");
        sb.Append("- **Severity for a folder:** in `.editorconfig`, `dotnet_diagnostic.").Append(id).Append(".severity = suggestion` (or `error`, `warning`, `silent`, `none`).\n");
        sb.Append("- **One occurrence:** `#pragma warning disable ").Append(id).Append("` with a comment saying why, then `#pragma warning restore ").Append(id).Append("`.\n");
        sb.Append("- **One project:** add a file with `id: ").Append(id).Append("` and `enabled: false` to that project's `.sagaro/rules/` folder.\n");
        sb.Append("- **Everywhere:** change `severity` or set `enabled: false` in `").Append(RulePaths.FileName(file)).Append("`, in a pull request.\n\n");
        sb.Append("How rule diagnostics work: [SR0001–SR4999](").Append(RuleIds.HelpUrlBase).Append(RuleIds.RuleHelpPage).Append(").\n");
    }

    private static void AppendCode(StringBuilder sb, string code)
    {
        string text = code.Replace("\r\n", "\n").Trim('\n').TrimEnd();
        int longest = FenceRun.Matches(text).Cast<Match>().Select(m => m.Length).DefaultIfEmpty(0).Max();
        string fence = new('`', Math.Max(3, longest + 1));
        sb.Append(fence).Append("csharp\n").Append(text).Append('\n').Append(fence).Append("\n\n");
    }

    private static string KindLabel(Rule rule) => rule.Kind switch
    {
        RuleKind.Require => "Must have (`require`): an attribute every matching declaration needs",
        RuleKind.Forbid => "Layer (`forbid`): namespaces this code mustn't use",
        _ when rule.IsReplaceRule => "Replace (`match` + `replace`): flags the code and offers the fix",
        _ => "Ban (`match`): flags the code",
    };

    private static string ScopeSummary(RuleScope? scope)
    {
        if (scope is null || scope.IsEmpty)
        {
            return "every C# file the rule file reaches";
        }

        List<string> parts = [];
        if (scope.Include.Count > 0)
        {
            parts.Add(string.Join(", ", scope.Include.Select(g => g.Trim())));
        }

        if (scope.Exclude.Count > 0)
        {
            parts.Add("not " + string.Join(", ", scope.Exclude.Select(g => g.Trim())));
        }

        if (scope.Projects.Count > 0)
        {
            parts.Add("projects " + string.Join(", ", scope.Projects.Select(g => g.Trim())));
        }

        return string.Join("; ", parts);
    }

    private static string AttributeName(string attribute)
    {
        string name = attribute.Trim();
        return name.EndsWith("Attribute", StringComparison.Ordinal) && name.Length > "Attribute".Length ? name.Substring(0, name.Length - "Attribute".Length) : name;
    }

    private static string DisplayPath(string path, string? relativeTo)
    {
        string p = path.Replace('\\', '/');
        if (!string.IsNullOrEmpty(relativeTo))
        {
            string root = relativeTo!.Replace('\\', '/').TrimEnd('/') + "/";
            if (p.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return p.Substring(root.Length);
            }
        }

        return p;
    }

    /// <summary>Text for a table cell: inline-escaped, with pipes escaped too.</summary>
    private static string Cell(string text) => Inline(text).Replace("|", "\\|");

    /// <summary>Escapes the Markdown characters that would change how running text renders.</summary>
    private static string Inline(string text)
    {
        StringBuilder sb = new(text.Length);
        foreach (char c in text.Replace("\r", "").Replace('\n', ' '))
        {
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>')
            {
                sb.Append('\\');
            }

            sb.Append(c);
        }

        return sb.ToString();
    }
}
