using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>
/// Reads and writes <c>.sagaro/dismissed.yaml</c> at the repo root: a list of <c>- id: ...</c> entries with a title
/// and optional <c>dismissedBy</c> / <c>reason</c>, sorted by id so diffs stay small. Same YAML subset as rule files.
/// </summary>
public static class DismissalFile
{
    /// <summary>Where the file lives, relative to the repo root.</summary>
    public const string RelativePath = ".sagaro/dismissed.yaml";

    private const string Header = "# Suggestions Sagaro Rules discovery won't show again (one entry per dismissed suggestion, sorted by id).\n";

    public static bool IsDismissalFile(string path)
    {
        string p = path.Replace('\\', '/');
        return p.EndsWith("/.sagaro/dismissed.yaml", StringComparison.OrdinalIgnoreCase)
            || p.EndsWith("/.sagaro/dismissed.yml", StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<DismissedSuggestion> Parse(string text)
    {
        List<DismissedSuggestion> entries = [];
        Dictionary<string, string>? current = null;
        foreach (string rawLine in text.Split('\n'))
        {
            string line = StripComment(rawLine.TrimEnd('\r'));
            string trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed.StartsWith("-", StringComparison.Ordinal))
            {
                Flush(current, entries);
                current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                trimmed = trimmed.Substring(1).Trim();
                if (trimmed.Length == 0)
                {
                    continue;
                }
            }

            int colon = trimmed.IndexOf(':');
            if (current is null || colon <= 0)
            {
                continue;
            }

            current[trimmed.Substring(0, colon).Trim()] = Unquote(trimmed.Substring(colon + 1).Trim());
        }

        Flush(current, entries);
        return entries;
    }

    public static string Render(IEnumerable<DismissedSuggestion> entries)
    {
        StringBuilder sb = new(Header);
        foreach (DismissedSuggestion entry in entries.GroupBy(e => e.Id, StringComparer.Ordinal).Select(g => g.Last()).OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            sb.Append("- id: ").Append(entry.Id).Append('\n');
            sb.Append("  title: ").Append(RuleParser.Quote(entry.Title)).Append('\n');
            if (!string.IsNullOrEmpty(entry.DismissedBy))
            {
                sb.Append("  dismissedBy: ").Append(RuleParser.Quote(entry.DismissedBy!)).Append('\n');
            }

            if (!string.IsNullOrEmpty(entry.Reason))
            {
                sb.Append("  reason: ").Append(RuleParser.Quote(entry.Reason!)).Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary>The file's new text with <paramref name="entry"/> added (or replacing an entry with the same id).</summary>
    public static string Dismiss(string? existingText, DismissedSuggestion entry) =>
        Render(Parse(existingText ?? "").Where(e => e.Id != entry.Id).Append(entry));

    /// <summary>Dismissed ids from a project's AdditionalFiles (how the analyzer sees the file).</summary>
    public static ImmutableHashSet<string> LoadIds(ImmutableArray<AdditionalText> files, CancellationToken cancellationToken) =>
        LoadIds(files, options: null, cancellationToken);

    /// <summary>Dismissed ids from a project's AdditionalFiles, the store's <c>dismissed.yaml</c> (<c>SagaroKind=dismissed</c>) included.</summary>
    public static ImmutableHashSet<string> LoadIds(ImmutableArray<AdditionalText> files, AnalyzerConfigOptionsProvider? options, CancellationToken cancellationToken)
    {
        ImmutableHashSet<string>.Builder ids = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        foreach (AdditionalText file in files)
        {
            SagaroFileMetadata metadata = SagaroFileMetadata.Of(file, options);
            bool isDismissal = metadata.Kind == SagaroFileKind.Dismissed || (metadata.Kind is null && IsDismissalFile(file.Path));
            if (isDismissal && file.GetText(cancellationToken)?.ToString() is { } text)
            {
                ids.UnionWith(Parse(text).Select(e => e.Id));
            }
        }

        return ids.ToImmutable();
    }

    /// <summary>The entries in <c>&lt;repoRoot&gt;/.sagaro/dismissed.yaml</c>; empty when it doesn't exist (how the CLI reads it).</summary>
    public static IReadOnlyList<DismissedSuggestion> ReadFromRepo(string repoRoot)
    {
        string path = Path.Combine(repoRoot, ".sagaro", "dismissed.yaml");
        return File.Exists(path) ? Parse(File.ReadAllText(path)) : [];
    }

    private static void Flush(Dictionary<string, string>? fields, List<DismissedSuggestion> entries)
    {
        if (fields is null || !fields.TryGetValue("id", out string? id) || id.Length == 0)
        {
            return;
        }

        entries.Add(new DismissedSuggestion(id, fields.TryGetValue("title", out string? title) ? title : "")
        {
            DismissedBy = fields.TryGetValue("dismissedBy", out string? by) ? by : null,
            Reason = fields.TryGetValue("reason", out string? reason) ? reason : null,
        });
    }

    private static string StripComment(string line)
    {
        char? quote = null;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quote is null && (c == '"' || c == '\''))
            {
                quote = c;
            }
            else if (quote == c && (c != '"' || line[i - 1] != '\\'))
            {
                quote = null;
            }
            else if (quote is null && c == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1])))
            {
                return line.Substring(0, i);
            }
        }

        return line;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[value.Length - 1] == value[0])
        {
            string inner = value.Substring(1, value.Length - 2);
            return value[0] == '"' ? inner.Replace("\\\"", "\"") : inner.Replace("''", "'");
        }

        return value;
    }
}
