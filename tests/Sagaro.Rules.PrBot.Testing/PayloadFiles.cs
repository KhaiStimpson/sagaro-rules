using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Testing;

/// <summary>
/// The recorded-style webhook payloads in <c>Payloads/</c>, named <c>&lt;event&gt;.&lt;what&gt;.json</c>, and the
/// <c>contoso/orders</c> repo they refer to (<c>Payloads/seed/contoso-orders.json</c>).
/// </summary>
public static class PayloadFiles
{
    public const string RuleCommand = "pull_request_review_comment.rule-command.json";
    public const string SuggestionRule = "pull_request_review_comment.suggestion-rule.json";
    public const string MergedPullRequest = "pull_request.closed-merged.json";
    public const string Ping = "ping.json";
    public const string InstallationCreated = "installation.created.json";

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Payloads");

    public static string Read(string fileName) => File.ReadAllText(Path.IsPathRooted(fileName) ? fileName : Path.Combine(Folder, fileName));

    /// <summary>
    /// The full path of a payload: a bare name is looked up in <see cref="Folder"/> first, anything else (or a bare name
    /// not found there) as a path relative to <paramref name="baseDirectory"/> (default: the current directory) or absolute.
    /// Null when no such file exists.
    /// </summary>
    public static string? Find(string nameOrPath, string? baseDirectory = null)
    {
        if (Path.GetFileName(nameOrPath) == nameOrPath)
        {
            string inFolder = Path.Combine(Folder, nameOrPath);
            if (File.Exists(inFolder))
            {
                return inFolder;
            }
        }

        string fullPath = baseDirectory is null ? Path.GetFullPath(nameOrPath) : Path.GetFullPath(nameOrPath, baseDirectory);
        return File.Exists(fullPath) ? fullPath : null;
    }

    /// <summary>The payload file names in <see cref="Folder"/>, sorted.</summary>
    public static IReadOnlyList<string> Available() =>
        [.. Directory.EnumerateFiles(Folder, "*.json").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];

    /// <summary>One plain line for a payload <see cref="Find"/> didn't find, listing the ones that exist.</summary>
    public static string NotFoundMessage(string nameOrPath) => $"No payload named {nameOrPath}. Available: {string.Join(", ", Available())}";

    /// <summary><c>pull_request_review_comment.rule-command.json</c> → <c>pull_request_review_comment</c>.</summary>
    public static string EventOf(string fileName) => Path.GetFileName(fileName).Split('.')[0];

    /// <summary>A fake GitHub holding <c>contoso/orders</c>: PR #41 (merged, with suggestions) and PR #42 (open).</summary>
    public static FakeGitHubApi SeededGitHub(TimeProvider? timeProvider = null)
    {
        FakeGitHubApi github = new(timeProvider ?? TimeProvider.System);
        FakeGitHubSeed.Apply(github, Read(Path.Combine("seed", "contoso-orders.json")));
        return github;
    }
}
