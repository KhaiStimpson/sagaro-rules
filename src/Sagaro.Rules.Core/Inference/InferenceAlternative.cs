namespace Sagaro.Rules.Core.Inference;

/// <summary>One way to read an ambiguous before snippet.</summary>
public sealed class InferenceAlternative
{
    public InferenceAlternative(string description, string match, string replace)
    {
        Description = description;
        Match = match;
        Replace = replace;
    }

    public string Description { get; }

    public string Match { get; }

    public string Replace { get; }
}
