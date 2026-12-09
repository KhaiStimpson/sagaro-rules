namespace Sagaro.Rules.Core.Discovery;

/// <summary>One place in the code that backs a suggestion. Line and column are 1-based.</summary>
public sealed class SuggestionLocation(string filePath, int line, int column, string snippet)
{
    public string FilePath { get; } = filePath;

    public int Line { get; } = line;

    public int Column { get; } = column;

    /// <summary>The source line, trimmed (and shortened when long).</summary>
    public string Snippet { get; } = snippet;
}
