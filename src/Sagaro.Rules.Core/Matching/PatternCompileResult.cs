namespace Sagaro.Rules.Core.Matching;

/// <summary>Either a compiled pattern or the reason the rule's <c>match</c> can't be used.</summary>
public sealed class PatternCompileResult
{
    private PatternCompileResult(CompiledPattern? pattern, string? error)
    {
        Pattern = pattern;
        Error = error;
    }

    public CompiledPattern? Pattern { get; }

    public string? Error { get; }

    public static PatternCompileResult Success(CompiledPattern pattern) => new(pattern, null);

    public static PatternCompileResult Failure(string error) => new(null, error);
}
