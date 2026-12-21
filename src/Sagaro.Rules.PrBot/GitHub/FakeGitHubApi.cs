using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>
/// GitHub in memory: repos with branches, commit snapshots, pull requests and review comments. Used by the tests, the
/// replay tool and local runs (<c>PrBot:UseFakeGitHub</c>); passes the same contract suite as <see cref="GitHubRestApi"/>.
/// </summary>
public sealed class FakeGitHubApi(TimeProvider timeProvider) : IGitHubApi
{
    private static readonly Uri Web = new("https://github.com/");

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Repository> _repos = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<FakeGitHubActivity> _activity = [];
    private long _nextCommentId = 900_000;
    private int _commitCounter;

    public FakeGitHubApi()
        : this(TimeProvider.System)
    {
    }

    /// <summary>The account replies are posted as.</summary>
    public GitHubUser BotUser { get; set; } = new("sagaro-rules[bot]", "Bot");

    /// <summary>Everything the bot did, oldest first.</summary>
    public IReadOnlyList<FakeGitHubActivity> Activity
    {
        get
        {
            lock (_gate)
            {
                return [.. _activity];
            }
        }
    }

    public IReadOnlyList<FakeGitHubActivity> ActivityOf(FakeGitHubActivityKind kind) => [.. Activity.Where(a => a.Kind == kind)];

    /// <summary>Makes <see cref="OpenPullRequestAsync"/> fail, as when the App may not open pull requests.</summary>
    public bool RefusePullRequests { get; set; }

    public void AddRepository(string owner, string name, string defaultBranch = "main")
    {
        lock (_gate)
        {
            _repos.TryAdd(owner + "/" + name, new Repository(owner, name, defaultBranch));
        }
    }

    /// <summary>
    /// Seeds a commit on <paramref name="branch"/> that adds or changes <paramref name="files"/> (path → text); a new branch
    /// starts from <paramref name="from"/> (or empty). Returns the commit sha (<paramref name="sha"/> when given).
    /// </summary>
    public string Commit(string owner, string name, string branch, IReadOnlyDictionary<string, string> files, string? from = null, string? sha = null)
    {
        lock (_gate)
        {
            Repository repo = _repos[owner + "/" + name];
            string? parent = repo.Branches.TryGetValue(branch, out string? tip) ? tip : from is null ? null : repo.Branches[from];
            return CommitLocked(repo, branch, parent, files, sha);
        }
    }

    public void AddPullRequest(string owner, string name, int number, string title, string headBranch, string baseBranch, bool merged = false, string body = "")
    {
        lock (_gate)
        {
            Repository repo = _repos[owner + "/" + name];
            repo.Pulls.Add(new Pull(number, title, body, headBranch, repo.Branches[headBranch], baseBranch, repo.Branches[baseBranch], merged));
        }
    }

    public void AddReviewComment(string owner, string name, ReviewComment comment)
    {
        lock (_gate)
        {
            _repos[owner + "/" + name].Comments.Add(comment);
        }
    }

    public Task<GitHubResult<RepoFile>> GetFileAsync(GitHubRepo repo, string path, string gitRef, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Snapshot(repo, gitRef) is not { } files)
            {
                return Done(GitHubResult<RepoFile>.Failure(GitHubErrorKind.NotFound, $"No commit or branch '{gitRef}' in {repo.FullName}."));
            }

            string normalized = Normalize(path);
            return Done(files.TryGetValue(normalized, out string? text)
                ? GitHubResult<RepoFile>.Success(new RepoFile(normalized, text, BlobSha(text)))
                : GitHubResult<RepoFile>.Failure(GitHubErrorKind.NotFound, $"{normalized} is not in {repo.FullName} at {gitRef}."));
        }
    }

    public Task<GitHubResult<IReadOnlyList<RepoEntry>>> ListDirectoryAsync(GitHubRepo repo, string path, string gitRef, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Snapshot(repo, gitRef) is not { } files)
            {
                return Done(GitHubResult<IReadOnlyList<RepoEntry>>.Failure(GitHubErrorKind.NotFound, $"No commit or branch '{gitRef}' in {repo.FullName}."));
            }

            string folder = Normalize(path).TrimEnd('/');
            string prefix = folder.Length == 0 ? "" : folder + "/";
            List<RepoEntry> entries = [.. files.Keys
                .Where(p => p.StartsWith(prefix, StringComparison.Ordinal))
                .Select(p => p[prefix.Length..])
                .Select(rest => rest.Contains('/', StringComparison.Ordinal)
                    ? new RepoEntry(rest[..rest.IndexOf('/', StringComparison.Ordinal)], prefix + rest[..rest.IndexOf('/', StringComparison.Ordinal)], false)
                    : new RepoEntry(rest, prefix + rest, true))
                .Distinct()
                .OrderBy(e => e.Name, StringComparer.Ordinal)];
            return Done(entries.Count == 0
                ? GitHubResult<IReadOnlyList<RepoEntry>>.Failure(GitHubErrorKind.NotFound, $"{folder} is not in {repo.FullName} at {gitRef}.")
                : GitHubResult<IReadOnlyList<RepoEntry>>.Success(entries));
        }
    }

    public Task<GitHubResult<PullRequestInfo>> GetPullRequestAsync(GitHubRepo repo, int number, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Done(Find(repo) is { } r && r.Pulls.FirstOrDefault(p => p.Number == number) is { } pull
                ? GitHubResult<PullRequestInfo>.Success(ToInfo(r, pull))
                : GitHubResult<PullRequestInfo>.Failure(GitHubErrorKind.NotFound, $"No pull request #{number} in {repo.FullName}."));
        }
    }

    public Task<GitHubResult<IReadOnlyList<GitRef>>> ListBranchesAsync(GitHubRepo repo, string prefix, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Find(repo) is not { } r)
            {
                return Done(GitHubResult<IReadOnlyList<GitRef>>.Failure(GitHubErrorKind.NotFound, $"No repository {repo.FullName}."));
            }

            IReadOnlyList<GitRef> branches = [.. r.Branches
                .Where(b => b.Key.StartsWith(prefix, StringComparison.Ordinal))
                .OrderBy(b => b.Key, StringComparer.Ordinal)
                .Select(b => new GitRef(b.Key, b.Value))];
            return Done(GitHubResult<IReadOnlyList<GitRef>>.Success(branches));
        }
    }

    public Task<GitHubResult<GitRef>> CreateBranchAsync(GitHubRepo repo, string branch, string sha, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Find(repo) is not { } r)
            {
                return Done(GitHubResult<GitRef>.Failure(GitHubErrorKind.NotFound, $"No repository {repo.FullName}."));
            }

            if (r.Branches.ContainsKey(branch))
            {
                return Done(GitHubResult<GitRef>.Failure(GitHubErrorKind.Conflict, $"Branch {branch} already exists."));
            }

            if (!r.Commits.ContainsKey(sha))
            {
                return Done(GitHubResult<GitRef>.Failure(GitHubErrorKind.Invalid, $"No commit {sha} in {repo.FullName}."));
            }

            r.Branches[branch] = sha;
            _activity.Add(new FakeGitHubActivity(FakeGitHubActivityKind.BranchCreated, repo.FullName, Branch: branch, Sha: sha));
            return Done(GitHubResult<GitRef>.Success(new GitRef(branch, sha)));
        }
    }

    public Task<GitHubResult<GitRef>> DeleteBranchAsync(GitHubRepo repo, GitRef branch, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Done(Find(repo) is { } r && r.Branches.Remove(branch.Name)
                ? GitHubResult<GitRef>.Success(branch)
                : GitHubResult<GitRef>.Failure(GitHubErrorKind.NotFound, $"No branch {branch.Name} in {repo.FullName}."));
        }
    }

    public Task<GitHubResult<FileCommit>> PutFileAsync(GitHubRepo repo, string branch, string path, string text, string message, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Find(repo) is not { } r || !r.Branches.TryGetValue(branch, out string? parent))
            {
                return Done(GitHubResult<FileCommit>.Failure(GitHubErrorKind.NotFound, $"No branch {branch} in {repo.FullName}."));
            }

            string normalized = Normalize(path);
            string sha = CommitLocked(r, branch, parent, new Dictionary<string, string> { [normalized] = text }, null);
            _activity.Add(new FakeGitHubActivity(FakeGitHubActivityKind.FileCommitted, repo.FullName, Branch: branch, Sha: sha, Path: normalized, Text: text, Message: message));
            return Done(GitHubResult<FileCommit>.Success(new FileCommit(branch, normalized, sha)));
        }
    }

    public Task<GitHubResult<PullRequestInfo>> OpenPullRequestAsync(GitHubRepo repo, NewPullRequest request, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Find(repo) is not { } r)
            {
                return Done(GitHubResult<PullRequestInfo>.Failure(GitHubErrorKind.NotFound, $"No repository {repo.FullName}."));
            }

            if (!r.Branches.TryGetValue(request.Head, out string? headSha) || !r.Branches.TryGetValue(request.Base, out string? baseSha))
            {
                return Done(GitHubResult<PullRequestInfo>.Failure(GitHubErrorKind.Invalid, $"{request.Head} or {request.Base} is not a branch of {repo.FullName}."));
            }

            if (RefusePullRequests)
            {
                return Done(GitHubResult<PullRequestInfo>.Failure(GitHubErrorKind.Forbidden, "Resource not accessible by integration"));
            }

            if (r.Pulls.Any(p => p.Head == request.Head && !p.Merged))
            {
                return Done(GitHubResult<PullRequestInfo>.Failure(GitHubErrorKind.Conflict, $"A pull request already exists for {request.Head}."));
            }

            int number = r.Pulls.Count == 0 ? 1 : r.Pulls.Max(p => p.Number) + 1;
            Pull pull = new(number, request.Title, request.Body, request.Head, headSha, request.Base, baseSha, false);
            r.Pulls.Add(pull);
            PullRequestInfo info = ToInfo(r, pull);
            _activity.Add(new FakeGitHubActivity(FakeGitHubActivityKind.PullRequestOpened, repo.FullName, Branch: request.Head, PullRequest: info));
            return Done(GitHubResult<PullRequestInfo>.Success(info));
        }
    }

    public Task<GitHubResult<ReviewComment>> ReplyToReviewCommentAsync(GitHubRepo repo, int pullRequestNumber, long commentId, string body, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Find(repo) is not { } r || r.Comments.FirstOrDefault(c => c.Id == commentId && c.PullRequestNumber == pullRequestNumber) is not { } parent)
            {
                return Done(GitHubResult<ReviewComment>.Failure(GitHubErrorKind.NotFound, $"No review comment {commentId} on #{pullRequestNumber} in {repo.FullName}."));
            }

            long id = ++_nextCommentId;
            ReviewComment reply = parent with
            {
                Id = id,
                Body = body,
                User = BotUser,
                InReplyToId = parent.InReplyToId ?? parent.Id,
                HtmlUrl = new Uri(Web, $"{repo.Owner}/{repo.Name}/pull/{pullRequestNumber}#discussion_r{id.ToString(CultureInfo.InvariantCulture)}"),
                CreatedAt = timeProvider.GetUtcNow(),
            };
            r.Comments.Add(reply);
            _activity.Add(new FakeGitHubActivity(FakeGitHubActivityKind.Replied, repo.FullName, Text: body, CommentId: commentId));
            return Done(GitHubResult<ReviewComment>.Success(reply));
        }
    }

    public Task<GitHubResult<ReactionContent>> AddReactionAsync(GitHubRepo repo, long commentId, ReactionContent content, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Find(repo) is not { } r || r.Comments.All(c => c.Id != commentId))
            {
                return Done(GitHubResult<ReactionContent>.Failure(GitHubErrorKind.NotFound, $"No review comment {commentId} in {repo.FullName}."));
            }

            _activity.Add(new FakeGitHubActivity(FakeGitHubActivityKind.Reacted, repo.FullName, CommentId: commentId, Reaction: content));
            return Done(GitHubResult<ReactionContent>.Success(content));
        }
    }

    public Task<GitHubResult<IReadOnlyList<ReviewComment>>> ListReviewCommentsAsync(GitHubRepo repo, int pullRequestNumber, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Find(repo) is not { } r || r.Pulls.All(p => p.Number != pullRequestNumber))
            {
                return Done(GitHubResult<IReadOnlyList<ReviewComment>>.Failure(GitHubErrorKind.NotFound, $"No pull request #{pullRequestNumber} in {repo.FullName}."));
            }

            IReadOnlyList<ReviewComment> comments = [.. r.Comments.Where(c => c.PullRequestNumber == pullRequestNumber).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)];
            return Done(GitHubResult<IReadOnlyList<ReviewComment>>.Success(comments));
        }
    }

    public Task<GitHubResult<IReadOnlyList<ReviewComment>>> ListReviewCommentsSinceAsync(GitHubRepo repo, DateTimeOffset since, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (Find(repo) is not { } r)
            {
                return Done(GitHubResult<IReadOnlyList<ReviewComment>>.Failure(GitHubErrorKind.NotFound, $"No repository {repo.FullName}."));
            }

            IReadOnlyList<ReviewComment> comments = [.. r.Comments.Where(c => c.CreatedAt >= since).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)];
            return Done(GitHubResult<IReadOnlyList<ReviewComment>>.Success(comments));
        }
    }

    private static Task<T> Done<T>(T value) => Task.FromResult(value);

    private static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');

    private static string BlobSha(string text) => GitSha("blob\0" + text);

    /// <summary>40 hex characters, like a git sha (not a real git object id; nothing here is security-relevant).</summary>
    private static string GitSha(string content) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))[..40];

    private static PullRequestInfo ToInfo(Repository repo, Pull pull)
    {
        string headSha = repo.Branches.TryGetValue(pull.Head, out string? tip) && !pull.Merged ? tip : pull.HeadSha;
        return new PullRequestInfo(
            pull.Number,
            pull.Title,
            pull.Body,
            new Uri(Web, $"{repo.Owner}/{repo.Name}/pull/{pull.Number.ToString(CultureInfo.InvariantCulture)}"),
            new GitRef(pull.Head, headSha),
            new GitRef(pull.Base, pull.BaseSha),
            pull.Merged);
    }

    private Repository? Find(GitHubRepo repo) => _repos.GetValueOrDefault(repo.Owner + "/" + repo.Name);

    private ImmutableDictionary<string, string>? Snapshot(GitHubRepo repo, string gitRef)
    {
        if (Find(repo) is not { } r)
        {
            return null;
        }

        string sha = r.Branches.TryGetValue(gitRef, out string? tip) ? tip : gitRef;
        return r.Commits.GetValueOrDefault(sha);
    }

    private string CommitLocked(Repository repo, string branch, string? parent, IReadOnlyDictionary<string, string> files, string? sha)
    {
        ImmutableDictionary<string, string> snapshot = parent is null ? ImmutableDictionary<string, string>.Empty : repo.Commits[parent];
        foreach (KeyValuePair<string, string> file in files)
        {
            snapshot = snapshot.SetItem(Normalize(file.Key), file.Value);
        }

        int counter = ++_commitCounter;
        string commitSha = sha ?? GitSha($"{repo.Owner}/{repo.Name}:{parent}:{counter.ToString(CultureInfo.InvariantCulture)}:{string.Join(",", files.Keys)}");
        repo.Commits[commitSha] = snapshot;
        repo.Branches[branch] = commitSha;
        return commitSha;
    }

    private sealed class Repository(string owner, string name, string defaultBranch)
    {
        public string Owner { get; } = owner;

        public string Name { get; } = name;

        public string DefaultBranch { get; } = defaultBranch;

        public Dictionary<string, string> Branches { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, ImmutableDictionary<string, string>> Commits { get; } = new(StringComparer.Ordinal);

        public List<Pull> Pulls { get; } = [];

        public List<ReviewComment> Comments { get; } = [];
    }

    private sealed record Pull(int Number, string Title, string Body, string Head, string HeadSha, string Base, string BaseSha, bool Merged);
}
