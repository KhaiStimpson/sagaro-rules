using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Testing;

/// <summary>An AdditionalFiles entry that lives in memory, as the compiler hands rule files to the analyzer.</summary>
public sealed class InMemoryAdditionalText(string path, string text) : AdditionalText
{
    public override string Path { get; } = path;

    public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
}
