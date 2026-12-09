namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>One entry of a directory listing; <see cref="IsFile"/> is false for folders.</summary>
public sealed record RepoEntry(string Name, string Path, bool IsFile);
