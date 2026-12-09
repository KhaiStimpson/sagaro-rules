namespace Sagaro.Rules.Core.Baselines;

/// <summary>One baselined violation: where it is, its fingerprint (see <see cref="BaselineFingerprint"/>) and the code, for humans.</summary>
public sealed class BaselineEntry
{
    public BaselineEntry(string file, string fingerprint, string snippet)
    {
        File = file;
        Fingerprint = fingerprint;
        Snippet = snippet;
    }

    /// <summary>Relative to the repo root, forward slashes.</summary>
    public string File { get; }

    public string Fingerprint { get; }

    /// <summary>The matched code on one line; not used for matching.</summary>
    public string Snippet { get; }
}
