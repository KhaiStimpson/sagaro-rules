using Sagaro.Rules.Core.Baselines;

namespace Sagaro.Rules.Testing;

/// <summary>
/// Builds a <c>.sagaro/baseline/&lt;id&gt;.json</c> at <see cref="TestPaths.RepoRoot"/> from the fingerprint inputs
/// (file, enclosing member, normalized code, occurrence), so tests say exactly which violation is baselined.
/// </summary>
public sealed class BaselineBuilder
{
    private readonly List<BaselineEntry> _entries = [];
    private string _ruleId = "SR0001";

    public string Path => TestPaths.RepoRoot + @".sagaro\baseline\" + _ruleId + ".json";

    public BaselineBuilder ForRule(string ruleId)
    {
        _ruleId = ruleId;
        return this;
    }

    /// <summary>Records the <paramref name="occurrence"/>th (0-based) match of <paramref name="normalizedCode"/> (tokens joined by spaces) in <paramref name="member"/>.</summary>
    public BaselineBuilder WithViolation(string relativeFile, string member, string normalizedCode, int occurrence = 0)
    {
        _entries.Add(new BaselineEntry(relativeFile, BaselineFingerprint.Compute(_ruleId, relativeFile, member, normalizedCode, occurrence), normalizedCode));
        return this;
    }

    public Baseline ToBaseline() => new(_ruleId, _entries);

    public string ToJson() => BaselineFile.Render(ToBaseline());
}
