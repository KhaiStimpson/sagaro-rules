using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>
/// <see cref="IGitHubApi"/> over GitHub's REST API (v2022-11-28), authenticated as the App installation. HTTP failures
/// become <see cref="GitHubError"/> values at this boundary.
/// </summary>
public sealed partial class GitHubRestApi(IHttpClientFactory httpClients, IInstallationTokenSource tokens, ILogger<GitHubRestApi> logger) : IGitHubApi
{
    private const int PageSize = 100;

    public Task<GitHubResult<RepoFile>> GetFileAsync(GitHubRepo repo, string path, string gitRef, CancellationToken cancellationToken) =>
        SendAsync(repo, HttpMethod.Get, Repo(repo, $"contents/{Path(path)}?ref={Uri.EscapeDataString(gitRef)}"), null, ReadFileAsync, cancellationToken);

    public Task<GitHubResult<IReadOnlyList<RepoEntry>>> ListDirectoryAsync(GitHubRepo repo, string path, string gitRef, CancellationToken cancellationToken) =>
        SendAsync(repo, HttpMethod.Get, Repo(repo, $"contents/{Path(path)}?ref={Uri.EscapeDataString(gitRef)}"), null, ReadDirectoryAsync, cancellationToken);

    public Task<GitHubResult<PullRequestInfo>> GetPullRequestAsync(GitHubRepo repo, int number, CancellationToken cancellationToken) =>
        SendAsync(repo, HttpMethod.Get, Repo(repo, $"pulls/{Number(number)}"), null, ReadPullRequestAsync, cancellationToken);

    public Task<GitHubResult<IReadOnlyList<GitRef>>> ListBranchesAsync(GitHubRepo repo, string prefix, CancellationToken cancellationToken) =>
        SendAsync(repo, HttpMethod.Get, Repo(repo, $"git/matching-refs/heads/{Path(prefix)}"), null, ReadBranchesAsync, cancellationToken);

    public Task<GitHubResult<GitRef>> CreateBranchAsync(GitHubRepo repo, string branch, string sha, CancellationToken cancellationToken) =>
        SendAsync(repo, HttpMethod.Post, Repo(repo, "git/refs"), new CreateRefRequest("refs/heads/" + branch, sha), ReadBranchAsync, cancellationToken);

    public Task<GitHubResult<GitRef>> DeleteBranchAsync(GitHubRepo repo, GitRef branch, CancellationToken cancellationToken) =>
        SendAsync(repo, HttpMethod.Delete, Repo(repo, $"git/refs/heads/{Path(branch.Name)}"), null, (_, _) => Task.FromResult(branch), cancellationToken);

    public async Task<GitHubResult<FileCommit>> PutFileAsync(GitHubRepo repo, string branch, string path, string text, string message, CancellationToken cancellationToken)
    {
        GitHubResult<RepoFile> existing = await GetFileAsync(repo, path, branch, cancellationToken);
        if (!existing.IsSuccess && existing.Error.Kind != GitHubErrorKind.NotFound)
        {
            return GitHubResult<FileCommit>.Failure(existing.Error);
        }

        PutContentRequest body = new(message, Convert.ToBase64String(Encoding.UTF8.GetBytes(text)), branch, existing.Value?.Sha);
        return await SendAsync(
            repo,
            HttpMethod.Put,
            Repo(repo, $"contents/{Path(path)}"),
            body,
            async (response, ct) => new FileCommit(branch, path, (await JsonAsync<PutContentResponseJson>(response, ct)).Commit.Sha),
            cancellationToken);
    }

    public Task<GitHubResult<PullRequestInfo>> OpenPullRequestAsync(GitHubRepo repo, NewPullRequest request, CancellationToken cancellationToken) =>
        SendAsync(repo, HttpMethod.Post, Repo(repo, "pulls"), new CreatePullRequestRequest(request.Title, request.Body, request.Head, request.Base), ReadPullRequestAsync, cancellationToken);

    public Task<GitHubResult<ReviewComment>> ReplyToReviewCommentAsync(GitHubRepo repo, int pullRequestNumber, long commentId, string body, CancellationToken cancellationToken) =>
        SendAsync(
            repo,
            HttpMethod.Post,
            Repo(repo, $"pulls/{Number(pullRequestNumber)}/comments/{commentId.ToString(CultureInfo.InvariantCulture)}/replies"),
            new BodyRequest(body),
            async (response, ct) => (await JsonAsync<ReviewCommentJson>(response, ct)).ToModel(),
            cancellationToken);

    public Task<GitHubResult<ReactionContent>> AddReactionAsync(GitHubRepo repo, long commentId, ReactionContent content, CancellationToken cancellationToken) =>
        SendAsync(
            repo,
            HttpMethod.Post,
            Repo(repo, $"pulls/comments/{commentId.ToString(CultureInfo.InvariantCulture)}/reactions"),
            new ReactionRequest(content.ApiName()),
            async (response, ct) => ReactionContents.FromApiName((await JsonAsync<ReactionJson>(response, ct)).Content) ?? content,
            cancellationToken);

    public Task<GitHubResult<IReadOnlyList<ReviewComment>>> ListReviewCommentsAsync(GitHubRepo repo, int pullRequestNumber, CancellationToken cancellationToken) =>
        ListCommentsAsync(repo, $"pulls/{Number(pullRequestNumber)}/comments?", cancellationToken);

    public Task<GitHubResult<IReadOnlyList<ReviewComment>>> ListReviewCommentsSinceAsync(GitHubRepo repo, DateTimeOffset since, CancellationToken cancellationToken) =>
        ListCommentsAsync(
            repo,
            $"pulls/comments?sort=created&direction=asc&since={Uri.EscapeDataString(since.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))}&",
            cancellationToken);

    internal static void AddStandardHeaders(HttpRequestMessage request)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("sagaro-rules-bot", "0.1"));
    }

    /// <summary>A failed connection, or HttpClient's timeout (a cancellation the caller didn't ask for).</summary>
    internal static bool IsUnreachable(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    internal static async Task<GitHubError> ErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string message = response.ReasonPhrase ?? "GitHub request failed";
        try
        {
            if (await response.Content.ReadFromJsonAsync<ErrorJson>(GitHubJson.Options, cancellationToken) is { Message: { } m })
            {
                message = m;
            }
        }
        catch (JsonException)
        {
        }

        GitHubErrorKind kind = response.StatusCode switch
        {
            HttpStatusCode.NotFound => GitHubErrorKind.NotFound,
            HttpStatusCode.Conflict => GitHubErrorKind.Conflict,
            HttpStatusCode.UnprocessableEntity when message.Contains("already exists", StringComparison.OrdinalIgnoreCase) => GitHubErrorKind.Conflict,
            HttpStatusCode.UnprocessableEntity => GitHubErrorKind.Invalid,
            HttpStatusCode.Forbidden when response.Headers.TryGetValues("x-ratelimit-remaining", out IEnumerable<string>? left) && left.Contains("0") => GitHubErrorKind.Unavailable,
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => GitHubErrorKind.Forbidden,
            HttpStatusCode.TooManyRequests => GitHubErrorKind.Unavailable,
            >= HttpStatusCode.InternalServerError => GitHubErrorKind.Unavailable,
            _ => GitHubErrorKind.Invalid,
        };
        return new GitHubError(kind, message);
    }

    private static string Repo(GitHubRepo repo, string rest) => $"repos/{Uri.EscapeDataString(repo.Owner)}/{Uri.EscapeDataString(repo.Name)}/{rest}";

    private static string Path(string path) => string.Join("/", path.Replace('\\', '/').Trim('/').Split('/').Select(Uri.EscapeDataString));

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static async Task<T> JsonAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        (await response.Content.ReadFromJsonAsync<T>(GitHubJson.Options, cancellationToken))!;

    private static async Task<RepoFile> ReadFileAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ContentJson content = await JsonAsync<ContentJson>(response, cancellationToken);
        byte[] bytes = Convert.FromBase64String((content.Content ?? "").Replace("\n", "", StringComparison.Ordinal));
        return new RepoFile(content.Path, Encoding.UTF8.GetString(bytes), content.Sha);
    }

    private static async Task<IReadOnlyList<RepoEntry>> ReadDirectoryAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        [.. (await JsonAsync<List<ContentJson>>(response, cancellationToken)).Select(c => new RepoEntry(c.Name, c.Path, c.Type == "file"))];

    private static async Task<PullRequestInfo> ReadPullRequestAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        (await JsonAsync<PullRequestJson>(response, cancellationToken)).ToModel();

    private static async Task<IReadOnlyList<GitRef>> ReadBranchesAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        [.. (await JsonAsync<List<RefJson>>(response, cancellationToken)).Select(ToBranch)];

    private static async Task<GitRef> ReadBranchAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        ToBranch(await JsonAsync<RefJson>(response, cancellationToken));

    private static GitRef ToBranch(RefJson json) => new(json.Ref["refs/heads/".Length..], json.Object.Sha);

    private async Task<GitHubResult<IReadOnlyList<ReviewComment>>> ListCommentsAsync(GitHubRepo repo, string pathAndQuery, CancellationToken cancellationToken)
    {
        List<ReviewComment> all = [];
        for (int page = 1; ; page++)
        {
            GitHubResult<List<ReviewCommentJson>> batch = await SendAsync(
                repo,
                HttpMethod.Get,
                Repo(repo, $"{pathAndQuery}per_page={PageSize.ToString(CultureInfo.InvariantCulture)}&page={page.ToString(CultureInfo.InvariantCulture)}"),
                null,
                JsonAsync<List<ReviewCommentJson>>,
                cancellationToken);
            if (!batch.IsSuccess)
            {
                return GitHubResult<IReadOnlyList<ReviewComment>>.Failure(batch.Error);
            }

            all.AddRange(batch.Value.Select(c => c.ToModel()));
            if (batch.Value.Count < PageSize)
            {
                return GitHubResult<IReadOnlyList<ReviewComment>>.Success(all);
            }
        }
    }

    private async Task<GitHubResult<T>> SendAsync<T>(
        GitHubRepo repo,
        HttpMethod method,
        string relativeUrl,
        object? body,
        Func<HttpResponseMessage, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
    {
        GitHubResult<string> token = await tokens.GetTokenAsync(repo.InstallationId, cancellationToken);
        if (!token.IsSuccess)
        {
            return GitHubResult<T>.Failure(token.Error);
        }

        using HttpRequestMessage request = new(method, relativeUrl);
        AddStandardHeaders(request);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body, body.GetType(), GitHubJson.Options), Encoding.UTF8, "application/json");
        }

        try
        {
            HttpClient http = httpClients.CreateClient(GitHubAppTokenSource.HttpClientName);
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LogCallFailed(logger, method.Method, (int)response.StatusCode);
                return GitHubResult<T>.Failure(await ErrorAsync(response, cancellationToken));
            }

            return GitHubResult<T>.Success(await read(response, cancellationToken));
        }
        catch (Exception exception) when (IsUnreachable(exception, cancellationToken))
        {
            LogUnreachable(logger, exception, method.Method);
            return GitHubResult<T>.Failure(GitHubErrorKind.Unavailable, "GitHub could not be reached.");
        }
        catch (JsonException exception)
        {
            LogUnexpectedResponse(logger, exception, method.Method);
            return GitHubResult<T>.Failure(GitHubErrorKind.Invalid, "GitHub returned a response the bot doesn't understand.");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "GitHub {Method} call failed with status {StatusCode}")]
    private static partial void LogCallFailed(ILogger logger, string method, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "GitHub could not be reached for a {Method} call")]
    private static partial void LogUnreachable(ILogger logger, Exception exception, string method);

    [LoggerMessage(Level = LogLevel.Warning, Message = "GitHub returned an unexpected response to a {Method} call")]
    private static partial void LogUnexpectedResponse(ILogger logger, Exception exception, string method);
}
