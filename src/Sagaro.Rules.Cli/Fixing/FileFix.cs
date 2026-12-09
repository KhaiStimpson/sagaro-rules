using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Cli.Fixing;

/// <summary>One file's text before and after fix-all, and how many fixes each rule made in it.</summary>
internal sealed class FileFix(string path, SourceText oldText, SourceText newText, IReadOnlyDictionary<string, int> fixedByRule)
{
    public string Path { get; } = path;

    public SourceText OldText { get; } = oldText;

    public SourceText NewText { get; } = newText;

    public IReadOnlyDictionary<string, int> FixedByRule { get; } = fixedByRule;

    public int Total => FixedByRule.Values.Sum();
}
