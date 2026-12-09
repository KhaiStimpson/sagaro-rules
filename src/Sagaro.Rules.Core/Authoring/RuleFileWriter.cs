using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Authoring;

/// <summary>Renders a draft as a <c>.sagaro/rules/SRxxxx-slug.yaml</c> file and picks its id and location.</summary>
public static class RuleFileWriter
{
    private static readonly Regex IdRegex = new(@"^SR(\d{4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The rule file's contents.</summary>
    public static string Render(string id, RuleDraft draft)
    {
        StringBuilder sb = new();
        sb.Append("# Created by Sagaro Rules").Append(draft.CreatedFrom is null ? "" : " from " + draft.CreatedFrom).Append('\n');
        sb.Append("id: ").Append(id).Append('\n');
        sb.Append("title: ").Append(RuleParser.Quote(draft.Title)).Append('\n');
        sb.Append("severity: ").Append(draft.Severity).Append("            # error | warning | info | hidden\n");
        if (draft.Message is not null)
        {
            sb.Append("message: ").Append(RuleParser.Quote(draft.Message)).Append('\n');
        }

        sb.Append("match: ").Append(RuleParser.Quote(draft.Match)).Append('\n');
        if (draft.Replace is not null)
        {
            sb.Append("replace: ").Append(RuleParser.Quote(draft.Replace)).Append('\n');
        }
        else
        {
            sb.Append("# replace: \"...\"            # add a replacement to get a code fix\n");
        }

        List<string> usings = draft.Usings.Where(u => !string.IsNullOrWhiteSpace(u)).ToList();
        if (usings.Count > 0)
        {
            sb.Append("usings:\n");
            foreach (string u in usings)
            {
                sb.Append("  - ").Append(u).Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary><c>SR0042-use-isblank-instead-of-string-isnullorwhitespace.yaml</c></summary>
    public static string FileName(string id, string title) => $"{id}-{Slug(title)}.yaml";

    /// <summary>The lowest id not used by any of <paramref name="existingRuleFiles"/> (paths or file names).</summary>
    public static string NextFreeId(IEnumerable<string> existingRuleFiles)
    {
        HashSet<int> used = [];
        foreach (string file in existingRuleFiles)
        {
            Match m = IdRegex.Match(Path.GetFileName(file));
            if (m.Success)
            {
                used.Add(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            }
        }

        int next = RuleIds.PoolFirst;
        while (used.Contains(next))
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

        DirectoryInfo dir = new(projectDir);
        for (DirectoryInfo? d = dir; d is not null; d = d.Parent)
        {
            if (Directory.Exists(Path.Combine(d.FullName, ".sagaro", "rules")) && d.FullName != projectDir)
            {
                return Path.Combine(d.FullName, ".sagaro", "rules");
            }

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
