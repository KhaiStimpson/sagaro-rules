namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ inferRule: before/after snippets, optionally where they are (names and types then come from that code).</summary>
internal sealed class InferRuleParams
{
    public string Before { get; set; } = "";

    public string After { get; set; } = "";

    public InferenceContextDto? Context { get; set; }
}

/// <summary>A position in a document.</summary>
internal sealed class InferenceContextDto
{
    public string Path { get; set; } = "";

    public PositionDto Position { get; set; } = new();
}

/// <summary>← inferRule.</summary>
internal sealed class InferRuleResult
{
    public RuleDraftDto Draft { get; set; } = new();

    public List<InferredPlaceholder> Placeholders { get; set; } = [];

    public List<AmbiguityDto> Ambiguities { get; set; } = [];

    public List<ProtocolError> Errors { get; set; } = [];

    public List<string>? Notes { get; set; }
}

/// <summary>A placeholder and the code it stands for, with where it is in before and after.</summary>
internal sealed class InferredPlaceholder
{
    public string Name { get; set; } = "";

    public string? Type { get; set; }

    public string Text { get; set; } = "";

    public List<TextSpanDto> Before { get; set; } = [];

    public List<TextSpanDto> After { get; set; } = [];
}

/// <summary>A 0-based [Start, Start + Length) range inside a text the client sent.</summary>
internal sealed class TextSpanDto
{
    public int Start { get; set; }

    public int Length { get; set; }
}

/// <summary>Shared code inference had to choose for.</summary>
internal sealed class AmbiguityDto
{
    public string Message { get; set; } = "";

    public List<AmbiguityOption> Options { get; set; } = [];
}

/// <summary>One reading of an ambiguous pair.</summary>
internal sealed class AmbiguityOption
{
    public string Label { get; set; } = "";

    public RuleDraftDto Draft { get; set; } = new();

    public List<InferredPlaceholder> Placeholders { get; set; } = [];
}

/// <summary>→ generalizeSelection: "Create Rule from Selection" on a range of a document (its current text, unsaved edits included).</summary>
internal sealed class GeneralizeSelectionParams
{
    public string Path { get; set; } = "";

    public RangeDto Range { get; set; } = new();
}

/// <summary>← generalizeSelection: the ban rule for the selected code, plus a replace-with-wrapper rule when a wrapper exists.</summary>
internal sealed class GeneralizeSelectionResult
{
    /// <summary>The first alternative (the ban rule); null when the selection isn't code a rule can match.</summary>
    public RuleDraftDto? Draft { get; set; }

    /// <summary>How the selected API reads, e.g. <c>string.IsNullOrWhiteSpace(...)</c>.</summary>
    public string Display { get; set; } = "";

    public List<DraftOption> Alternatives { get; set; } = [];

    public List<ProtocolError> Errors { get; set; } = [];
}

/// <summary>A labelled rule draft to choose from.</summary>
internal sealed class DraftOption
{
    public string Label { get; set; } = "";

    public RuleDraftDto Draft { get; set; } = new();
}
