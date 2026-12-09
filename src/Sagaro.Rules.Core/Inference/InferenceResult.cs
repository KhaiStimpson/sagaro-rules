using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Inference;

/// <summary>What <see cref="RuleInference.Infer"/> made of a before/after pair. Failures are values, never exceptions.</summary>
public sealed class InferenceResult
{
    private InferenceResult(
        InferenceStatus status,
        string? error,
        SnippetKind? kind,
        RuleDraft? draft,
        IReadOnlyList<InferredBinding> bindings,
        IReadOnlyList<InferenceAmbiguity> ambiguities,
        IReadOnlyList<string> notes,
        string? canonicalMatch,
        string? canonicalReplace)
    {
        Status = status;
        Error = error;
        Kind = kind;
        Draft = draft;
        Bindings = bindings;
        Ambiguities = ambiguities;
        Notes = notes;
        CanonicalMatch = canonicalMatch;
        CanonicalReplace = canonicalReplace;
    }

    public InferenceStatus Status { get; }

    public bool IsSuccess => Status == InferenceStatus.Success;

    /// <summary>Why there is no rule, in plain English (set unless <see cref="Status"/> is <see cref="InferenceStatus.Success"/>).</summary>
    public string? Error { get; }

    public SnippetKind? Kind { get; }

    /// <summary>A ready rule: title, message, match, replace and usings.</summary>
    public RuleDraft? Draft { get; }

    public string? Match => Draft?.Match;

    public string? Replace => Draft?.Replace;

    /// <summary>Each placeholder and the before/after code it came from, in order of first appearance in before.</summary>
    public IReadOnlyList<InferredBinding> Bindings { get; }

    /// <summary>Code that appears more than once in before, with the readings a UI can offer.</summary>
    public IReadOnlyList<InferenceAmbiguity> Ambiguities { get; }

    /// <summary>Things worth telling the user about the rule (e.g. the replacement shares no code with the original).</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary><see cref="Match"/> with placeholders renamed <c>p1</c>, <c>p2</c>, … and whitespace normalized; equal for equivalent rules.</summary>
    public string? CanonicalMatch { get; }

    /// <summary><see cref="Replace"/> in the same canonical form as <see cref="CanonicalMatch"/>.</summary>
    public string? CanonicalReplace { get; }

    internal static InferenceResult Invalid(string error) => new(InferenceStatus.Invalid, error, null, null, [], [], [], null, null);

    internal static InferenceResult NoChange(SnippetKind kind) =>
        new(InferenceStatus.NoChange, "Before and after are the same code, so there is nothing to make a rule from.", kind, null, [], [], [], null, null);

    internal static InferenceResult Success(
        SnippetKind kind,
        RuleDraft draft,
        IReadOnlyList<InferredBinding> bindings,
        IReadOnlyList<InferenceAmbiguity> ambiguities,
        IReadOnlyList<string> notes,
        string canonicalMatch,
        string canonicalReplace) =>
        new(InferenceStatus.Success, null, kind, draft, bindings, ambiguities, notes, canonicalMatch, canonicalReplace);
}
