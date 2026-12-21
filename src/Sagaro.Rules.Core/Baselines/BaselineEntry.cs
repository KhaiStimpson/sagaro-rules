namespace Sagaro.Rules.Core.Baselines;

/// <summary>One baselined violation: where it is, its fingerprint (see <see cref="BaselineFingerprint"/>) and the code, for humans.</summary>
public sealed class BaselineEntry(string file, string fingerprint, string snippet)
{
    /// <summary>Relative to the repo root, forward slashes.</summary>
    public string File { get; } = file;

    public string Fingerprint { get; } = fingerprint;

    /// <summary>The matched code on one line; not used for matching.</summary>
    public string Snippet { get; } = snippet;
}
