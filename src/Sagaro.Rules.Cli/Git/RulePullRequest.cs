namespace Sagaro.Rules.Cli.Git;

/// <summary>
/// Opens a PR that adds one rule file, the way the PR bot does (docs/pr-bot.md): a branch <c>sagaro-rules/SRxxxx-slug</c>
/// cut from the default branch, one commit, <c>feat(rules): add SRxxxx title</c>. The work happens in a temporary
/// worktree, so the user's checkout is never touched.
/// </summary>
internal interface IRulePullRequests
{
    Task<(string? Url, string? Error)> OpenAsync(RulePullRequest request, CancellationToken cancellationToken);
}

internal sealed record RulePullRequest(string RepoRoot, string RelativePath, string Content, string Branch, string Title, string Body, string? BaseBranch);

/// <summary>The real one: git (worktree, commit, push) and the GitHub CLI (<c>gh pr create</c>).</summary>
internal sealed class GitHubRulePullRequests : IRulePullRequests
{
    public async Task<(string? Url, string? Error)> OpenAsync(RulePullRequest request, CancellationToken cancellationToken)
    {
        string root = request.RepoRoot;
        string baseBranch = request.BaseBranch ?? await DefaultBranchAsync(root, cancellationToken).ConfigureAwait(false);
        ProcessResult fetch = await ProcessRunner.GitAsync(root, cancellationToken, "fetch", "origin", baseBranch).ConfigureAwait(false);
        if (!fetch.Succeeded)
        {
            return (null, $"git fetch origin {baseBranch} failed: {fetch.Message}");
        }

        string worktree = Path.Combine(Path.GetTempPath(), "sagaro-promote-" + Guid.NewGuid().ToString("N")[..8]);
        ProcessResult add = await ProcessRunner.GitAsync(root, cancellationToken, "worktree", "add", "-b", request.Branch, worktree, "origin/" + baseBranch).ConfigureAwait(false);
        if (!add.Succeeded)
        {
            return (null, $"Couldn't make the branch {request.Branch}: {add.Message}");
        }

        try
        {
            string file = Path.Combine(worktree, request.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, request.Content, cancellationToken).ConfigureAwait(false);
            foreach (string[] step in new[]
            {
                new[] { "add", "--", request.RelativePath },
                ["commit", "-m", request.Title],
                ["push", "-u", "origin", request.Branch],
            })
            {
                ProcessResult result = await ProcessRunner.GitAsync(worktree, cancellationToken, step).ConfigureAwait(false);
                if (!result.Succeeded)
                {
                    return (null, $"git {step[0]} failed: {result.Message}");
                }
            }

            string gh = Environment.GetEnvironmentVariable("SAGARO_GH") is { Length: > 0 } custom ? custom : "gh";
            ProcessResult pr = await ProcessRunner.RunAsync(gh, ["pr", "create", "--base", baseBranch, "--head", request.Branch, "--title", request.Title, "--body", request.Body], worktree, cancellationToken).ConfigureAwait(false);
            return pr.Succeeded
                ? (pr.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault(l => l.StartsWith("http", StringComparison.Ordinal)) ?? pr.Output.Trim(), null)
                : (null, $"The branch {request.Branch} is pushed, but gh pr create failed: {pr.Message}");
        }
        finally
        {
            await ProcessRunner.GitAsync(root, CancellationToken.None, "worktree", "remove", "--force", worktree).ConfigureAwait(false);
        }
    }

    private static async Task<string> DefaultBranchAsync(string root, CancellationToken cancellationToken)
    {
        ProcessResult head = await ProcessRunner.GitAsync(root, cancellationToken, "symbolic-ref", "--short", "refs/remotes/origin/HEAD").ConfigureAwait(false);
        string name = head.Succeeded ? head.Output.Trim() : "origin/main";
        return name.StartsWith("origin/", StringComparison.Ordinal) ? name["origin/".Length..] : name;
    }
}
