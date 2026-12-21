using System.Text;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Authoring;

/// <summary>Renders a rule or draft as rule-file text (<see cref="RuleFilePlacement"/> picks its id, name and folder).</summary>
public static class RuleFileWriter
{
    /// <summary>
    /// The first line of every rule file the tools write. Editors without a schema mapping for <c>.sagaro/rules</c>
    /// (notably VS 2026's YAML editor, which honours only this modeline) get completion and validation from it.
    /// </summary>
    public const string SchemaModeline = "# yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-rule.schema.json";

    /// <summary>The rule file's contents.</summary>
    public static string Render(string id, RuleDraft draft)
    {
        Rule rule = new()
        {
            Id = id,
            Title = draft.Title,
            Severity = draft.Severity,
            Message = draft.Message,
            Match = draft.Match,
            Replace = draft.Replace,
        };
        foreach (string u in draft.Usings)
        {
            rule.Usings.Add(u);
        }

        if (draft.ForbidNamespaces.Count > 0)
        {
            ForbidSpec forbid = new();
            foreach (string ns in draft.ForbidNamespaces)
            {
                forbid.Namespaces.Add(ns);
            }

            rule.Forbid = forbid;
            rule.Match = "";
            rule.Replace = null;
        }

        if (draft.ScopeProjects.Count > 0)
        {
            RuleScope scope = new();
            foreach (string project in draft.ScopeProjects)
            {
                scope.Projects.Add(project);
            }

            rule.Scope = scope;
        }

        return Render(rule, CreatedByComment(draft));
    }

    /// <summary><c># Created by Sagaro Rules</c>, plus <c> from ...</c> when the draft says where it came from.</summary>
    public static string CreatedByComment(RuleDraft draft) =>
        "# Created by Sagaro Rules" + (draft.CreatedFrom is null ? "" : " from " + draft.CreatedFrom);

    /// <summary>
    /// A rule file for every field of <paramref name="rule"/> in format v1 (docs/rule-format.md); parsing the result gives
    /// the same rule. The first line is <see cref="SchemaModeline"/>; <paramref name="headerComment"/>
    /// (e.g. <c># Created by ...</c>) goes on the second.
    /// </summary>
    public static string Render(Rule rule, string? headerComment = null)
    {
        StringBuilder sb = new();
        sb.Append(SchemaModeline).Append('\n');
        if (headerComment is not null)
        {
            sb.Append(headerComment).Append('\n');
        }

        sb.Append("id: ").Append(rule.Id).Append('\n');
        sb.Append("title: ").Append(RuleParser.Quote(rule.Title)).Append('\n');
        sb.Append("severity: ").Append(rule.Severity).Append("            # error | warning | info | hidden\n");
        AppendScalar(sb, "message", rule.Message);
        if (!rule.Enabled)
        {
            sb.Append("enabled: false\n");
        }

        AppendScalar(sb, "helpUrl", rule.HelpUrl);
        switch (rule.Kind)
        {
            case RuleKind.Require:
                RequireSpec require = rule.Require!;
                sb.Append("require:\n");
                sb.Append("  on: ").Append(require.On).Append('\n');
                AppendScalar(sb, "  derivesFrom", require.DerivesFrom);
                AppendScalar(sb, "  withAttribute", require.WithAttribute);
                AppendBlockList(sb, "  anyAttribute", require.AnyAttribute, "    ");
                break;
            case RuleKind.Forbid:
                sb.Append("forbid:\n");
                AppendBlockList(sb, "  namespaces", rule.Forbid!.Namespaces, "    ");
                break;
            default:
                if (rule.Matches.Count > 1)
                {
                    AppendBlockList(sb, "match", rule.Matches, "  ");
                }
                else
                {
                    AppendScalar(sb, "match", rule.Match);
                }

                if (rule.Replace is not null)
                {
                    AppendScalar(sb, "replace", rule.Replace);
                }
                else
                {
                    sb.Append("# replace: \"...\"            # add a replacement to get a code fix\n");
                }

                AppendBlockList(sb, "usings", rule.Usings, "  ");
                break;
        }

        if (rule.Examples is { } examples)
        {
            sb.Append("examples:\n");
            AppendScalar(sb, "  bad", examples.Bad);
            AppendScalar(sb, "  good", examples.Good);
        }

        if (rule.Scope is { IsEmpty: false } scope)
        {
            sb.Append("scope:\n");
            AppendFlowList(sb, "  include", scope.Include);
            AppendFlowList(sb, "  exclude", scope.Exclude);
            AppendFlowList(sb, "  projects", scope.Projects);
        }

        return sb.ToString();
    }

    /// <summary>Writes <c>key: value</c>: a <c>|</c> block for multi-line text when it round-trips exactly, otherwise double quotes.</summary>
    private static void AppendScalar(StringBuilder sb, string key, string? value)
    {
        if (value is null)
        {
            return;
        }

        string indent = new(' ', key.Length - key.TrimStart().Length + 2);
        string body = value.TrimEnd('\n');
        bool block = value.IndexOf('\n') >= 0
            && value.IndexOf('\r') < 0
            && body.Length > 0
            && body[0] != ' '
            && value.Length - body.Length <= 1
            && body.Split('\n').All(line => line.Trim().Length > 0 || line.Length == 0);
        if (!block)
        {
            sb.Append(key).Append(": ").Append(RuleParser.Quote(value)).Append('\n');
            return;
        }

        sb.Append(key).Append(value.EndsWith("\n", StringComparison.Ordinal) ? ": |\n" : ": |-\n");
        foreach (string line in body.Split('\n'))
        {
            sb.Append(line.Length == 0 ? "" : indent + line).Append('\n');
        }
    }

    private static void AppendBlockList(StringBuilder sb, string key, IEnumerable<string> items, string itemIndent)
    {
        List<string> list = items.Where(i => !string.IsNullOrWhiteSpace(i)).ToList();
        if (list.Count == 0)
        {
            return;
        }

        sb.Append(key).Append(":\n");
        foreach (string item in list)
        {
            sb.Append(itemIndent).Append("- ").Append(IsPlainSafe(item) ? item : RuleParser.Quote(item)).Append('\n');
        }
    }

    private static void AppendFlowList(StringBuilder sb, string key, IList<string> items)
    {
        if (items.Count > 0)
        {
            sb.Append(key).Append(": [").Append(string.Join(", ", items.Select(RuleParser.Quote))).Append("]\n");
        }
    }

    /// <summary>True when <paramref name="value"/> reads back the same without quotes.</summary>
    private static bool IsPlainSafe(string value) =>
        value.Length > 0
        && value.Trim() == value
        && "\"'[{|>@`&*!%#-".IndexOf(value[0]) < 0
        && value.IndexOf(": ", StringComparison.Ordinal) < 0
        && value.IndexOf(" #", StringComparison.Ordinal) < 0
        && value.IndexOf(',') < 0
        && value.IndexOf('\n') < 0
        && !value.EndsWith(":", StringComparison.Ordinal);
}
