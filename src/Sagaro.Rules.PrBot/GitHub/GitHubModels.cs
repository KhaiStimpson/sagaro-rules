namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>A repository the App is installed on; the installation id travels with it so the adapter can get a token.</summary>
public sealed record GitHubRepo(long InstallationId, string Owner, string Name)
{
    public string FullName => $"{Owner}/{Name}";
}

/// <summary>A GitHub account; <see cref="Type"/> is <c>User</c>, <c>Bot</c> or <c>Organization</c>.</summary>
public sealed record GitHubUser(string Login, string Type)
{
    public bool IsBot => string.Equals(Type, "Bot", StringComparison.OrdinalIgnoreCase)
        || Login.EndsWith("[bot]", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A branch name and the commit it points at.</summary>
public sealed record GitRef(string Name, string Sha);

/// <summary>One entry of a directory listing; <see cref="IsFile"/> is false for folders.</summary>
public sealed record RepoEntry(string Name, string Path, bool IsFile);

/// <summary>A file's text at a ref; <see cref="Sha"/> is the blob sha.</summary>
public sealed record RepoFile(string Path, string Text, string Sha);

public sealed record FileCommit(string CommitSha);

public sealed record PullRequestInfo(int Number, string Title, string Body, Uri HtmlUrl, GitRef Head, GitRef Base, bool Merged);

public sealed record NewPullRequest(string Title, string Body, string Head, string Base);
