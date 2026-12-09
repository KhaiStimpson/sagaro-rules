using System.Text;

namespace Sagaro.Rules.Cli.Fixing;

/// <summary>A unified diff (<c>--- a/x</c>, <c>+++ b/x</c>, <c>@@</c> hunks with 3 lines of context), as git prints it.</summary>
internal static class UnifiedDiff
{
    private const int Context = 3;

    public static string Create(string path, string oldText, string newText)
    {
        string[] a = Lines(oldText);
        string[] b = Lines(newText);
        List<(char Kind, string Line)> ops = Diff(a, b);
        StringBuilder sb = new();
        sb.Append("--- a/").Append(path).Append('\n').Append("+++ b/").Append(path).Append('\n');

        List<int> changes = [.. Enumerable.Range(0, ops.Count).Where(i => ops[i].Kind != ' ')];
        int c = 0;
        while (c < changes.Count)
        {
            int first = changes[c];
            int last = first;
            while (c + 1 < changes.Count && changes[c + 1] - last <= Context * 2 + 1)
            {
                last = changes[++c];
            }

            c++;
            int start = Math.Max(0, first - Context);
            int end = Math.Min(ops.Count, last + Context + 1);
            (int oldStart, int newStart) = Position(ops, start);
            int oldCount = ops.Skip(start).Take(end - start).Count(o => o.Kind != '+');
            int newCount = ops.Skip(start).Take(end - start).Count(o => o.Kind != '-');
            sb.Append("@@ -").Append(oldStart + (oldCount == 0 ? 0 : 1)).Append(',').Append(oldCount)
                .Append(" +").Append(newStart + (newCount == 0 ? 0 : 1)).Append(',').Append(newCount).Append(" @@\n");
            for (int i = start; i < end; i++)
            {
                sb.Append(ops[i].Kind).Append(ops[i].Line).Append('\n');
            }
        }

        return sb.ToString();
    }

    private static (int Old, int New) Position(List<(char Kind, string Line)> ops, int upTo)
    {
        int oldLine = 0;
        int newLine = 0;
        for (int i = 0; i < upTo; i++)
        {
            if (ops[i].Kind != '+')
            {
                oldLine++;
            }

            if (ops[i].Kind != '-')
            {
                newLine++;
            }
        }

        return (oldLine, newLine);
    }

    private static string[] Lines(string text)
    {
        string normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (normalized.EndsWith('\n'))
        {
            normalized = normalized[..^1];
        }

        return normalized.Length == 0 ? [] : normalized.Split('\n');
    }

    /// <summary>Line diff: common prefix and suffix trimmed, then an LCS table over what's left.</summary>
    private static List<(char Kind, string Line)> Diff(string[] a, string[] b)
    {
        int prefix = 0;
        while (prefix < a.Length && prefix < b.Length && a[prefix] == b[prefix])
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < a.Length - prefix && suffix < b.Length - prefix && a[a.Length - 1 - suffix] == b[b.Length - 1 - suffix])
        {
            suffix++;
        }

        int n = a.Length - prefix - suffix;
        int m = b.Length - prefix - suffix;
        int[,] lcs = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
        {
            for (int j = m - 1; j >= 0; j--)
            {
                lcs[i, j] = a[prefix + i] == b[prefix + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        List<(char, string)> ops = [.. a.Take(prefix).Select(l => (' ', l))];
        int x = 0;
        int y = 0;
        while (x < n || y < m)
        {
            if (x < n && y < m && a[prefix + x] == b[prefix + y])
            {
                ops.Add((' ', a[prefix + x]));
                x++;
                y++;
            }
            else if (x < n && (y == m || lcs[x + 1, y] >= lcs[x, y + 1]))
            {
                ops.Add(('-', a[prefix + x]));
                x++;
            }
            else
            {
                ops.Add(('+', b[prefix + y]));
                y++;
            }
        }

        ops.AddRange(a.Skip(a.Length - suffix).Select(l => (' ', l)));
        return ops;
    }
}
