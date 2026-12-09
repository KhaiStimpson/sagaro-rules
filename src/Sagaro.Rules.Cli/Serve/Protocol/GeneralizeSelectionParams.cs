namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ generalizeSelection: "Create Rule from Selection" on a range of a document (its current text, unsaved edits included).</summary>
internal sealed class GeneralizeSelectionParams
{
    public string Path { get; set; } = "";

    public RangeDto Range { get; set; } = new();
}
