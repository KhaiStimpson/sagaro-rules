namespace Sagaro.Rules.Core.Baselines;

/// <summary>A parsed baseline file, or why it couldn't be read.</summary>
public sealed class BaselineParseResult
{
    private BaselineParseResult(Baseline? baseline, string? error)
    {
        Baseline = baseline;
        Error = error;
    }

    public Baseline? Baseline { get; }

    public string? Error { get; }

    internal static BaselineParseResult Success(Baseline baseline) => new(baseline, null);

    internal static BaselineParseResult Failure(string error) => new(null, error);
}
