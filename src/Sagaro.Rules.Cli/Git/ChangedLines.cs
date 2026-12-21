using System.Globalization;
using System.Text.RegularExpressions;

namespace Sagaro.Rules.Cli.Git;

/// <summary>
/// What changed since a ref (<c>check --changed-since</c>): per file, the lines added or modified in the working tree
/// compared with the merge base of the ref and HEAD, plus untracked files (all their lines).
/// </summary>
internal sealed partial class ChangedLines
{
    private readonly Dictionary<string, HashSet<int>?> _byFile;

    private ChangedLines(Dictionary<string, HashSet<int>?> byFile)
    {
        _byFile = byFile;
    }

    /// <summary>Changed files (absolute paths).</summary>
    public IEnumerable<string> Files => _byFile.Keys;

    public bool Contains(string file) => _byFile.ContainsKey(Path.GetFullPath(file));

    /// <summary>True when <paramref name="line"/> (1-based) of <paramref name="file"/> was added or changed (every line of a new file).</summary>
    public bool Contains(string file, int line) =>
        _byFile.TryGetValue(Path.GetFullPath(file), out HashSet<int>? lines) && (lines is null || lines.Contains(line));

    /// <summary>The changes since <paramref name="reference"/>, or an error sentence (not a git repo, unknown ref).</summary>
    public static async Task<(ChangedLines? Changes, string? Error)> SinceAsync(string directory, string reference, CancellationToken cancellationToken)
    {
        ProcessResult top = await ProcessRunner.GitAsync(directory, cancellationToken, "rev-parse", "--show-toplevel").ConfigureAwait(false);
        if (!top.Succeeded)
        {
            return (null, $"--changed-since needs a git repo, and {directory} isn't in one ({top.Message}).");
        }

        string root = top.Output.Trim();
        ProcessResult mergeBase = await ProcessRunner.GitAsync(root, cancellationToken, "merge-base", reference, "HEAD").ConfigureAwait(false);
        if (!mergeBase.Succeeded)
        {
            return (null, $"'{reference}' isn't a commit or branch git knows here ({mergeBase.Message}). Try origin/main, or fetch it first.");
        }

        ProcessResult diff = await ProcessRunner.GitAsync(root, cancellationToken, "-c", "core.quotepath=off", "diff", "--unified=0", "--no-color", "--no-ext-diff", "--src-prefix=a/", "--dst-prefix=b/", "--diff-filter=AMR", mergeBase.Output.Trim()).ConfigureAwait(false);
        ProcessResult untracked = await ProcessRunner.GitAsync(root, cancellationToken, "-c", "core.quotepath=off", "ls-files", "--others", "--exclude-standard").ConfigureAwait(false);
        Dictionary<string, HashSet<int>?> byFile = Parse(root, diff.Output);
        foreach (string file in untracked.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            byFile[Path.GetFullPath(Path.Combine(root, file))] = null;
        }

        return (new ChangedLines(byFile), null);
    }

    /// <summary>Only these files, every line.</summary>
    public static ChangedLines WholeFiles(IEnumerable<string> files) =>
        new(files.ToDictionary(f => Path.GetFullPath(f), _ => (HashSet<int>?)null, StringComparer.OrdinalIgnoreCase));

    /// <summary>Parses <c>git diff --unified=0</c>: each <c>+++ b/path</c> and its <c>@@ -a,b +c,d @@</c> hunks.</summary>
    internal static Dictionary<string, HashSet<int>?> Parse(string root, string diff)
    {
        Dictionary<string, HashSet<int>?> byFile = new(StringComparer.OrdinalIgnoreCase);
        HashSet<int>? current = null;
        foreach (string raw in diff.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("+++ ", StringComparison.Ordinal))
            {
                string name = line[4..].TrimEnd('\t'); // git ends a name that has spaces with a tab
                if (name == "/dev/null")
                {
                    current = null;
                    continue;
                }

                name = name.StartsWith("b/", StringComparison.Ordinal) ? name[2..] : name;
                current = [];
                byFile[Path.GetFullPath(Path.Combine(root, name))] = current;
                continue;
            }

            Match hunk = HunkRegex().Match(line);
            if (hunk.Success && current is not null)
            {
                int start = int.Parse(hunk.Groups[1].Value, CultureInfo.InvariantCulture);
                int count = hunk.Groups[2].Success ? int.Parse(hunk.Groups[2].Value, CultureInfo.InvariantCulture) : 1;
                for (int i = 0; i < count; i++)
                {
                    current.Add(start + i);
                }
            }
        }

        return byFile;
    }

    [GeneratedRegex(@"^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@")]
    private static partial Regex HunkRegex();
}
