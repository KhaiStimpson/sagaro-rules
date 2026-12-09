using System.Text.RegularExpressions;

namespace Sagaro.Rules.Core.Inference;

/// <summary>Reads GitHub <c>```suggestion</c> blocks out of a review comment body.</summary>
public static class SuggestionBlocks
{
    private static readonly Regex Opening = new(@"^\s*(`{3,}|~{3,})\s*suggestion\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Each block's body (lines joined with <c>\n</c>), in order. An empty block (a suggested deletion) gives <c>""</c>.</summary>
    public static IReadOnlyList<string> Extract(string commentBody)
    {
        List<string> blocks = [];
        string[] lines = Lines(commentBody);
        for (int i = 0; i < lines.Length; i++)
        {
            Match open = Opening.Match(lines[i]);
            if (!open.Success)
            {
                continue;
            }

            string fence = open.Groups[1].Value;
            List<string> body = [];
            for (i++; i < lines.Length && !IsClosing(lines[i], fence); i++)
            {
                body.Add(lines[i]);
            }

            blocks.Add(string.Join("\n", body));
        }

        return blocks;
    }

    /// <summary>The comment's lines (CRLF or LF) with every fenced block's lines removed, so commands inside code are ignored.</summary>
    internal static IEnumerable<string> LinesOutsideFences(string commentBody)
    {
        string? fence = null;
        foreach (string line in Lines(commentBody))
        {
            string trimmed = line.Trim();
            if (fence is null && (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)))
            {
                fence = new string(trimmed[0], trimmed.TakeWhile(c => c == trimmed[0]).Count());
                continue;
            }

            if (fence is not null)
            {
                if (IsClosing(line, fence))
                {
                    fence = null;
                }

                continue;
            }

            yield return line;
        }
    }

    internal static string[] Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    private static bool IsClosing(string line, string fence)
    {
        string trimmed = line.Trim();
        return trimmed.Length >= fence.Length && trimmed.All(c => c == fence[0]);
    }
}
