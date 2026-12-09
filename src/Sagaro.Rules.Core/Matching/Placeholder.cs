namespace Sagaro.Rules.Core.Matching;

/// <summary><c>$name$</c> or <c>$name:Type$</c> in a pattern.</summary>
public sealed class Placeholder
{
    public Placeholder(string name, string? type)
    {
        Name = name;
        Type = type;
    }

    public string Name { get; }

    /// <summary>The required type of the bound expression, or null for any expression.</summary>
    public string? Type { get; }
}
