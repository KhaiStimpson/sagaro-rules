namespace Sagaro.Rules.Core.Matching;

/// <summary><c>$name$</c> or <c>$name:Type$</c> in a pattern.</summary>
public sealed class Placeholder(string name, string? type)
{
    public string Name { get; } = name;

    /// <summary>The required type of the bound expression, or null for any expression.</summary>
    public string? Type { get; } = type;
}
