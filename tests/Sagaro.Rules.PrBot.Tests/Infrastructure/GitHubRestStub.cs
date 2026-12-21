using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Tests.Infrastructure;

/// <summary>
/// A local stand-in for api.github.com: answers the REST calls the bot makes with GitHub's documented JSON shapes and
/// status codes, backed by a <see cref="FakeGitHubApi"/>. Checks the App JWT (RS256, issuer) on the token exchange
/// and the installation token on every other call. In-process only; nothing goes over the network.
/// </summary>
internal sealed partial class GitHubRestStub(FakeGitHubApi backing, RSA appPublicKey, string appId, TimeProvider time) : HttpMessageHandler
{
    private const int TokenLifetimeMinutes = 60;

    private static readonly GitHubRepo Any = new(0, "", "");

    private readonly Lock _gate = new();
    private readonly HashSet<string> _tokens = [];
    private int _tokenCounter;

    public int TokenRequests { get; private set; }

    public List<string> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath.TrimStart('/');
        Dictionary<string, string> query = Query(request.RequestUri);
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (_gate)
        {
            Requests.Add($"{request.Method} {path}");
        }

        if (!request.Headers.Accept.Any(a => a.MediaType == "application/vnd.github+json") || !request.Headers.Contains("X-GitHub-Api-Version"))
        {
            return Error(HttpStatusCode.BadRequest, "Missing GitHub API headers");
        }

        if (TokenRoute().Match(path) is { Success: true })
        {
            return IssueToken(request);
        }

        if (!HasInstallationToken(request))
        {
            return Error(HttpStatusCode.Unauthorized, "Bad credentials");
        }

        Match repo = RepoRoute().Match(path);
        if (!repo.Success)
        {
            return Error(HttpStatusCode.NotFound, "Not Found");
        }

        GitHubRepo target = Any with { Owner = Uri.UnescapeDataString(repo.Groups[1].Value), Name = Uri.UnescapeDataString(repo.Groups[2].Value) };
        string rest = repo.Groups[3].Value;
        HttpMethod method = request.Method;
        Match m;
        if ((m = Regex.Match(rest, "^contents/(.*)$")).Success)
        {
            string filePath = Uri.UnescapeDataString(m.Groups[1].Value);
            return method == HttpMethod.Put
                ? await PutContentAsync(target, filePath, JsonNode.Parse(body!)!, cancellationToken)
                : await GetContentAsync(target, filePath, query.GetValueOrDefault("ref") ?? "main", cancellationToken);
        }

        if ((m = Regex.Match(rest, @"^git/matching-refs/heads/(.*)$")).Success)
        {
            GitHubResult<IReadOnlyList<GitRef>> branches = await backing.ListBranchesAsync(target, Uri.UnescapeDataString(m.Groups[1].Value), cancellationToken);
            return branches.IsSuccess
                ? Json(HttpStatusCode.OK, new JsonArray([.. branches.Value.Select(RefJson)]))
                : Error(branches.Error);
        }

        if (rest == "git/refs" && method == HttpMethod.Post)
        {
            JsonNode input = JsonNode.Parse(body!)!;
            string name = input["ref"]!.GetValue<string>()["refs/heads/".Length..];
            GitHubResult<GitRef> created = await backing.CreateBranchAsync(target, name, input["sha"]!.GetValue<string>(), cancellationToken);
            return created.IsSuccess
                ? Json(HttpStatusCode.Created, RefJson(created.Value))
                : created.Error.Kind == GitHubErrorKind.Conflict ? Error(HttpStatusCode.UnprocessableEntity, "Reference already exists") : Error(created.Error);
        }

        if ((m = Regex.Match(rest, "^git/refs/heads/(.+)$")).Success && method == HttpMethod.Delete)
        {
            GitHubResult<GitRef> deleted = await backing.DeleteBranchAsync(target, new GitRef(Uri.UnescapeDataString(m.Groups[1].Value), ""), cancellationToken);
            return deleted.IsSuccess ? new HttpResponseMessage(HttpStatusCode.NoContent) : Error(HttpStatusCode.UnprocessableEntity, "Reference does not exist");
        }

        if (rest == "pulls" && method == HttpMethod.Post)
        {
            JsonNode input = JsonNode.Parse(body!)!;
            GitHubResult<PullRequestInfo> opened = await backing.OpenPullRequestAsync(
                target,
                new NewPullRequest(Text(input, "title"), Text(input, "body"), Text(input, "head"), Text(input, "base")),
                cancellationToken);
            return opened.IsSuccess ? Json(HttpStatusCode.Created, PullJson(target, opened.Value)) : Error(opened.Error);
        }

        if ((m = Regex.Match(rest, @"^pulls/(\d+)$")).Success && method == HttpMethod.Get)
        {
            GitHubResult<PullRequestInfo> pull = await backing.GetPullRequestAsync(target, Int(m.Groups[1].Value), cancellationToken);
            return pull.IsSuccess ? Json(HttpStatusCode.OK, PullJson(target, pull.Value)) : Error(pull.Error);
        }

        if ((m = Regex.Match(rest, @"^pulls/(\d+)/comments/(\d+)/replies$")).Success && method == HttpMethod.Post)
        {
            GitHubResult<ReviewComment> reply = await backing.ReplyToReviewCommentAsync(
                target, Int(m.Groups[1].Value), long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), Text(JsonNode.Parse(body!)!, "body"), cancellationToken);
            return reply.IsSuccess ? Json(HttpStatusCode.Created, CommentJson(target, reply.Value)) : Error(reply.Error);
        }

        if ((m = Regex.Match(rest, @"^pulls/comments/(\d+)/reactions$")).Success && method == HttpMethod.Post)
        {
            string content = Text(JsonNode.Parse(body!)!, "content");
            if (ReactionContents.FromApiName(content) is not { } reaction)
            {
                return Error(HttpStatusCode.UnprocessableEntity, "Validation Failed");
            }

            GitHubResult<ReactionContent> added = await backing.AddReactionAsync(target, long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), reaction, cancellationToken);
            return added.IsSuccess
                ? Json(HttpStatusCode.Created, new JsonObject { ["id"] = 7001, ["node_id"] = "REA_lATO", ["content"] = content, ["created_at"] = Iso(time.GetUtcNow()) })
                : Error(added.Error);
        }

        if ((m = Regex.Match(rest, @"^pulls/(\d+)/comments$")).Success && method == HttpMethod.Get)
        {
            return Page(target, await backing.ListReviewCommentsAsync(target, Int(m.Groups[1].Value), cancellationToken), query);
        }

        if (rest == "pulls/comments" && method == HttpMethod.Get)
        {
            DateTimeOffset since = query.TryGetValue("since", out string? s) ? DateTimeOffset.Parse(s, CultureInfo.InvariantCulture) : DateTimeOffset.MinValue;
            return Page(target, await backing.ListReviewCommentsSinceAsync(target, since, cancellationToken), query);
        }

        return Error(HttpStatusCode.NotFound, "Not Found");
    }

    [GeneratedRegex(@"^app/installations/(\d+)/access_tokens$")]
    private static partial Regex TokenRoute();

    [GeneratedRegex(@"^repos/([^/]+)/([^/]+)/(.+)$")]
    private static partial Regex RepoRoute();

    private static Dictionary<string, string> Query(Uri uri) =>
        uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => p.Length > 1 ? Uri.UnescapeDataString(p[1]) : "", StringComparer.Ordinal);

    private static int Int(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static string Text(JsonNode node, string key) => node[key]!.GetValue<string>();

    private static string Iso(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static JsonObject RefJson(GitRef branch) => new()
    {
        ["ref"] = "refs/heads/" + branch.Name,
        ["node_id"] = "REF_kwDO",
        ["url"] = "https://api.github.com/repos/contoso/orders/git/refs/heads/" + branch.Name,
        ["object"] = new JsonObject { ["sha"] = branch.Sha, ["type"] = "commit" },
    };

    private static JsonObject PullJson(GitHubRepo repo, PullRequestInfo pull) => new()
    {
        ["url"] = $"https://api.github.com/repos/{repo.Owner}/{repo.Name}/pulls/{pull.Number}",
        ["id"] = 2049310000 + pull.Number,
        ["html_url"] = pull.HtmlUrl.ToString(),
        ["number"] = pull.Number,
        ["state"] = pull.Merged ? "closed" : "open",
        ["title"] = pull.Title,
        ["body"] = pull.Body.Length == 0 ? null : pull.Body,
        ["merged"] = pull.Merged,
        ["head"] = new JsonObject { ["label"] = $"{repo.Owner}:{pull.Head.Name}", ["ref"] = pull.Head.Name, ["sha"] = pull.Head.Sha },
        ["base"] = new JsonObject { ["label"] = $"{repo.Owner}:{pull.Base.Name}", ["ref"] = pull.Base.Name, ["sha"] = pull.Base.Sha },
    };

    private static JsonObject CommentJson(GitHubRepo repo, ReviewComment comment) => new()
    {
        ["url"] = $"https://api.github.com/repos/{repo.Owner}/{repo.Name}/pulls/comments/{comment.Id}",
        ["id"] = comment.Id,
        ["path"] = comment.Path,
        ["commit_id"] = comment.CommitId,
        ["original_commit_id"] = comment.OriginalCommitId,
        ["user"] = new JsonObject { ["login"] = comment.User.Login, ["id"] = 1, ["type"] = comment.User.Type },
        ["body"] = comment.Body,
        ["created_at"] = Iso(comment.CreatedAt),
        ["updated_at"] = Iso(comment.CreatedAt),
        ["html_url"] = comment.HtmlUrl.ToString(),
        ["pull_request_url"] = $"https://api.github.com/repos/{repo.Owner}/{repo.Name}/pulls/{comment.PullRequestNumber}",
        ["in_reply_to_id"] = comment.InReplyToId,
        ["start_line"] = comment.StartLine,
        ["original_start_line"] = comment.OriginalStartLine,
        ["line"] = comment.Line,
        ["original_line"] = comment.OriginalLine,
        ["side"] = comment.Side,
        ["subject_type"] = "line",
    };

    private static HttpResponseMessage Json(HttpStatusCode status, JsonNode node) =>
        new(status) { Content = new StringContent(node.ToJsonString(), Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Error(HttpStatusCode status, string message) =>
        Json(status, new JsonObject { ["message"] = message, ["documentation_url"] = "https://docs.github.com/rest" });

    private static HttpResponseMessage Error(GitHubError error) => error.Kind switch
    {
        GitHubErrorKind.NotFound => Error(HttpStatusCode.NotFound, "Not Found"),
        GitHubErrorKind.Conflict => Error(HttpStatusCode.UnprocessableEntity, error.Message + " (already exists)"),
        GitHubErrorKind.Forbidden => Error(HttpStatusCode.Forbidden, "Resource not accessible by integration"),
        GitHubErrorKind.Unavailable => Error(HttpStatusCode.ServiceUnavailable, "Service unavailable"),
        _ => Error(HttpStatusCode.UnprocessableEntity, "Validation Failed"),
    };

    private static HttpResponseMessage Page(GitHubRepo repo, GitHubResult<IReadOnlyList<ReviewComment>> comments, Dictionary<string, string> query)
    {
        if (!comments.IsSuccess)
        {
            return Error(comments.Error);
        }

        int perPage = query.TryGetValue("per_page", out string? p) ? Int(p) : 30;
        int page = query.TryGetValue("page", out string? n) ? Int(n) : 1;
        return Json(HttpStatusCode.OK, new JsonArray([.. comments.Value.Skip((page - 1) * perPage).Take(perPage).Select(c => (JsonNode)CommentJson(repo, c))]));
    }

    private async Task<HttpResponseMessage> GetContentAsync(GitHubRepo repo, string path, string gitRef, CancellationToken cancellationToken)
    {
        GitHubResult<RepoFile> file = await backing.GetFileAsync(repo, path, gitRef, cancellationToken);
        if (file.IsSuccess)
        {
            string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(file.Value.Text));
            string wrapped = string.Join("\n", Enumerable.Range(0, (encoded.Length + 59) / 60).Select(i => encoded.Substring(i * 60, Math.Min(60, encoded.Length - (i * 60))))) + "\n";
            return Json(HttpStatusCode.OK, new JsonObject
            {
                ["type"] = "file",
                ["encoding"] = "base64",
                ["size"] = file.Value.Text.Length,
                ["name"] = Path.GetFileName(file.Value.Path),
                ["path"] = file.Value.Path,
                ["content"] = wrapped,
                ["sha"] = file.Value.Sha,
            });
        }

        GitHubResult<IReadOnlyList<RepoEntry>> folder = await backing.ListDirectoryAsync(repo, path, gitRef, cancellationToken);
        return folder.IsSuccess
            ? Json(HttpStatusCode.OK, new JsonArray([.. folder.Value.Select(e => (JsonNode)new JsonObject
            {
                ["type"] = e.IsFile ? "file" : "dir",
                ["name"] = e.Name,
                ["path"] = e.Path,
                ["sha"] = "0000000000000000000000000000000000000000",
                ["size"] = 0,
            })]))
            : Error(HttpStatusCode.NotFound, "Not Found");
    }

    private async Task<HttpResponseMessage> PutContentAsync(GitHubRepo repo, string path, JsonNode input, CancellationToken cancellationToken)
    {
        string branch = Text(input, "branch");
        GitHubResult<RepoFile> existing = await backing.GetFileAsync(repo, path, branch, cancellationToken);
        string? givenSha = input["sha"]?.GetValue<string>();
        if (existing.IsSuccess && givenSha is null)
        {
            return Error(HttpStatusCode.UnprocessableEntity, "Invalid request.\n\n\"sha\" wasn't supplied.");
        }

        if (existing.IsSuccess && givenSha != existing.Value.Sha)
        {
            return Error(HttpStatusCode.Conflict, $"{path} does not match {givenSha}");
        }

        string text = Encoding.UTF8.GetString(Convert.FromBase64String(Text(input, "content")));
        GitHubResult<FileCommit> commit = await backing.PutFileAsync(repo, branch, path, text, Text(input, "message"), cancellationToken);
        return commit.IsSuccess
            ? Json(existing.IsSuccess ? HttpStatusCode.OK : HttpStatusCode.Created, new JsonObject
            {
                ["content"] = new JsonObject { ["name"] = Path.GetFileName(path), ["path"] = path, ["type"] = "file" },
                ["commit"] = new JsonObject { ["sha"] = commit.Value.CommitSha, ["message"] = Text(input, "message") },
            })
            : Error(commit.Error);
    }

    private HttpResponseMessage IssueToken(HttpRequestMessage request)
    {
        if (request.Method != HttpMethod.Post || request.Headers.Authorization is not { Scheme: "Bearer", Parameter: { } jwt } || !IsValidAppJwt(jwt))
        {
            return Error(HttpStatusCode.Unauthorized, "A JSON web token could not be decoded");
        }

        lock (_gate)
        {
            TokenRequests++;
            string token = $"ghs_stub{++_tokenCounter:D4}";
            _tokens.Add(token);
            return Json(HttpStatusCode.Created, new JsonObject
            {
                ["token"] = token,
                ["expires_at"] = Iso(time.GetUtcNow().AddMinutes(TokenLifetimeMinutes)),
                ["permissions"] = new JsonObject { ["contents"] = "write", ["pull_requests"] = "write", ["metadata"] = "read" },
                ["repository_selection"] = "selected",
            });
        }
    }

    private bool HasInstallationToken(HttpRequestMessage request)
    {
        lock (_gate)
        {
            return request.Headers.Authorization is { Scheme: "Bearer", Parameter: { } token } && _tokens.Contains(token);
        }
    }

    private bool IsValidAppJwt(string jwt)
    {
        string[] parts = jwt.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        byte[] signed = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
        if (!appPublicKey.VerifyData(signed, System.Buffers.Text.Base64Url.DecodeFromChars(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
        {
            return false;
        }

        using JsonDocument claims = JsonDocument.Parse(System.Buffers.Text.Base64Url.DecodeFromChars(parts[1]));
        long now = time.GetUtcNow().ToUnixTimeSeconds();
        return claims.RootElement.GetProperty("iss").GetString() == appId
            && claims.RootElement.GetProperty("iat").GetInt64() <= now
            && claims.RootElement.GetProperty("exp").GetInt64() > now;
    }
}
