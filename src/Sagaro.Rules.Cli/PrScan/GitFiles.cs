using Sagaro.Rules.Cli.Git;

namespace Sagaro.Rules.Cli.PrScan;

/// <summary><c>git show &lt;commit&gt;:&lt;path&gt;</c> in a repo; null when git, the commit or the file isn't there.</summary>
internal sealed class GitFiles(string repository)
{
    private readonly Dictionary<string, string?> _cache = new(StringComparer.Ordinal);

    public string? FileAt(string commit, string path)
    {
        string key = commit + ":" + path.Replace('\\', '/');
        if (_cache.TryGetValue(key, out string? cached))
        {
            return cached;
        }

        string? text = Show(key);
        _cache[key] = text;
        return text;
    }

    private string? Show(string spec) =>
        ProcessRunner.Run("git", ["show", spec], repository, Timeout.InfiniteTimeSpan) is { Succeeded: true } shown ? shown.Output : null;
}
