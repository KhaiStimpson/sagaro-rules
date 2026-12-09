using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>Turns syntax into evidence locations, and skips generated files.</summary>
internal static class SourceLocations
{
    private const int MaxSnippet = 120;

    public static SuggestionLocation From(SyntaxNode node) => From(node.SyntaxTree, node.Span);

    public static SuggestionLocation From(SyntaxTree tree, TextSpan span)
    {
        FileLinePositionSpan position = tree.GetLineSpan(span);
        SourceText text = tree.GetText();
        string line = text.Lines[position.StartLinePosition.Line].ToString().Trim();
        if (line.Length > MaxSnippet)
        {
            line = line.Substring(0, MaxSnippet - 3) + "...";
        }

        return new SuggestionLocation(tree.FilePath, position.StartLinePosition.Line + 1, position.StartLinePosition.Character + 1, line);
    }

    /// <summary>Evidence in file, line, column order, capped at <paramref name="max"/>.</summary>
    public static IReadOnlyList<SuggestionLocation> Ordered(IEnumerable<SuggestionLocation> locations, int max) =>
        locations
            .OrderBy(l => l.FilePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(l => l.Line)
            .ThenBy(l => l.Column)
            .Take(Math.Max(0, max))
            .ToList();

    /// <summary><c>obj/</c>, <c>*.g.cs</c>, <c>*.designer.cs</c>, <c>*.generated.cs</c>: nobody writes these by hand.</summary>
    public static bool IsGenerated(SyntaxTree tree)
    {
        string path = tree.FilePath.Replace('\\', '/');
        return path.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0
            || path.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".designer.cs", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase);
    }

    public static string FileName(string path) => Path.GetFileName(path.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar));

    public static string Plural(int count, string singular, string plural) => count == 1 ? $"1 {singular}" : $"{count} {plural}";
}
