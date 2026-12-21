namespace Sagaro.Rules.Core.Inference;

/// <summary>One way to read an ambiguous before snippet.</summary>
public sealed class InferenceAlternative(string description, string match, string replace)
{
    public string Description { get; } = description;

    public string Match { get; } = match;

    public string Replace { get; } = replace;
}
