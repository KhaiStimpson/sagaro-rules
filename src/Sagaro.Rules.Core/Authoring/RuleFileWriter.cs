using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Authoring;

/// <summary>Renders a draft as a <c>.sagaro/rules/SRxxxx-slug.yaml</c> file and picks its id and location.</summary>
public static class RuleFileWriter
{
    /// <summary>
    /// The first line of every rule file the tools write. Editors without a schema mapping for <c>.sagaro/rules</c>
    /// (notably VS 2026's YAML editor, which honours only this modeline) get completion and validation from it.
    /// </summary>
    public const string SchemaModeline = "# yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-rule.schema.json";

    private static readonly Regex IdRegex = new(@"^SR(\d{4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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

    /// <summary><c>SR0042-use-isblank-instead-of-string-isnullorwhitespace.yaml</c></summary>
    public static string FileName(string id, string title) => $"{id}-{Slug(title)}.yaml";

    /// <summary>The lowest repo id (<c>SR0001</c>-<c>SR3999</c>) not used by any of <paramref name="existingRuleFiles"/> (paths or file names).</summary>
    public static string NextFreeId(IEnumerable<string> existingRuleFiles) => NextFreeId(existingRuleFiles, RuleLayer.Repo);

    /// <summary>
    /// The lowest id not used by any of <paramref name="existingRuleFiles"/> (paths, file names or ids) in the range for
    /// <paramref name="layer"/>: <c>SR0001</c>-<c>SR3999</c> in the repo, <c>SR4000</c>-<c>SR4999</c> in the store.
    /// When the range is full, the last id in it (which then fails as a duplicate, with a message saying so).
    /// </summary>
    public static string NextFreeId(IEnumerable<string> existingRuleFiles, RuleLayer layer)
    {
        HashSet<int> used = [];
        foreach (string file in existingRuleFiles)
        {
            Match m = IdRegex.Match(RulePaths.FileName(file));
            if (m.Success)
            {
                used.Add(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            }
        }

        (int first, int last) = RuleIds.RangeFor(RuleLayers.IsStore(layer));
        int next = first;
        while (used.Contains(next) && next < last)
        {
            next++;
        }

        return RuleIds.Format(next);
    }

    /// <summary>Files already on disk in <paramref name="folder"/>; empty when it doesn't exist or can't be read.</summary>
    public static IReadOnlyList<string> FilesOnDisk(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Repo rules go next to the solution (or the nearest Directory.Build.props); project rules go next to the csproj.</summary>
    public static string RulesFolder(string? projectFilePath, string? solutionFilePath, RuleLayer layer)
    {
        string projectDir = Path.GetDirectoryName(projectFilePath) ?? Directory.GetCurrentDirectory();
        if (layer == RuleLayer.Project)
        {
            return Path.Combine(projectDir, ".sagaro", "rules");
        }

        // A project's own .sagaro only counts as the repo's when the project sits at the repo root.
        if (SagaroRoot.ForProject(projectDir) is { } root && (root != projectDir || SagaroRoot.HasGit(projectDir)))
        {
            return Path.Combine(root, ".sagaro", "rules");
        }

        // The repo's first rule: next to the shared build settings, never outside the repo.
        for (DirectoryInfo? d = new(projectDir); d is not null; d = SagaroRoot.HasGit(d.FullName) ? null : d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Directory.Build.props")))
            {
                return Path.Combine(d.FullName, ".sagaro", "rules");
            }
        }

        string? solutionDir = Path.GetDirectoryName(solutionFilePath);
        return Path.Combine(solutionDir ?? projectDir, ".sagaro", "rules");
    }

    private static string Slug(string title)
    {
        StringBuilder sb = new();
        foreach (char c in title)
        {
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
            else if (sb.Length > 0 && sb[sb.Length - 1] != '-')
            {
                sb.Append('-');
            }

            if (sb.Length >= 40)
            {
                break;
            }
        }

        return sb.ToString().Trim('-');
    }
}
