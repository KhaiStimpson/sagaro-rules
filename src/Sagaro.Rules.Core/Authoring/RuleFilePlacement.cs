using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Authoring;

/// <summary>Picks a new rule file's id, name and folder.</summary>
public static class RuleFilePlacement
{
    private static readonly Regex IdRegex = new(@"^SR(\d{4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary><c>SR0042-use-isblank-instead-of-string-isnullorwhitespace.yaml</c></summary>
    public static string FileName(string id, string title) => $"{id}-{Slug(title)}.yaml";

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

        return RuleIds.NextFree(used, RuleLayers.IsStore(layer));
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
