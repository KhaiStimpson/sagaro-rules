using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Inference;

/// <summary>Code that appears in both snippets and becomes one placeholder.</summary>
internal sealed class SharedCode
{
    public SharedCode(string key)
    {
        Key = key;
    }

    /// <summary>Whitespace-normalized text; equal keys mean equivalent code.</summary>
    public string Key { get; }

    /// <summary>Occurrences in the before snippet, in source order.</summary>
    public List<ExpressionSyntax> Before { get; } = [];

    /// <summary>Occurrences in the after snippet, in source order.</summary>
    public List<ExpressionSyntax> After { get; } = [];

    public string Name { get; set; } = "";

    public string? Type { get; set; }
}
