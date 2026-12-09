using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>
/// Serializer settings for GitHub's REST and webhook JSON: snake_case, nulls left out, and a missing required field
/// is a <see cref="JsonException"/> rather than a null that fails later.
/// </summary>
internal static class GitHubJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static int NumberFromUrl(string url) =>
        int.TryParse(url.TrimEnd('/').Split('/')[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;
}

internal sealed record UserJson(string Login, string? Type = null)
{
    public GitHubUser ToModel() => new(Login, Type ?? "User");
}

internal sealed record ReviewCommentJson(
    long Id,
    string Path,
    string CommitId,
    string OriginalCommitId,
    string HtmlUrl,
    string PullRequestUrl,
    UserJson User,
    DateTimeOffset CreatedAt,
    string? Body = null,
    int? Line = null,
    int? StartLine = null,
    int? OriginalLine = null,
    int? OriginalStartLine = null,
    string? Side = null,
    long? InReplyToId = null)
{
    public ReviewComment ToModel() => new(
        Id,
        GitHubJson.NumberFromUrl(PullRequestUrl),
        Body ?? "",
        Path,
        Line,
        StartLine,
        OriginalLine,
        OriginalStartLine,
        Side ?? "RIGHT",
        CommitId,
        OriginalCommitId,
        new Uri(HtmlUrl),
        User.ToModel(),
        InReplyToId,
        CreatedAt);
}

internal sealed record BranchJson(string Ref, string Sha);

internal sealed record PullRequestJson(int Number, string Title, string HtmlUrl, BranchJson Head, BranchJson Base, string? Body = null, bool? Merged = null)
{
    public PullRequestInfo ToModel() =>
        new(Number, Title, Body ?? "", new Uri(HtmlUrl), new GitRef(Head.Ref, Head.Sha), new GitRef(Base.Ref, Base.Sha), Merged ?? false);
}

internal sealed record RepositoryJson(string Name, string FullName, UserJson Owner);

internal sealed record InstallationJson(long Id);

internal sealed record ReviewCommentEventJson(
    string Action,
    ReviewCommentJson Comment,
    PullRequestJson PullRequest,
    RepositoryJson Repository,
    UserJson Sender,
    InstallationJson? Installation = null);

internal sealed record PullRequestEventJson(
    string Action,
    int Number,
    PullRequestJson PullRequest,
    RepositoryJson Repository,
    UserJson Sender,
    InstallationJson? Installation = null);

internal sealed record ContentJson(string Type, string Name, string Path, string Sha, string? Content = null, string? Encoding = null);

internal sealed record RefObjectJson(string Sha);

internal sealed record RefJson(string Ref, RefObjectJson Object);

internal sealed record CommitJson(string Sha);

internal sealed record PutContentResponseJson(CommitJson Commit);

internal sealed record AccessTokenJson(string Token, DateTimeOffset ExpiresAt);

internal sealed record ReactionJson(long Id, string Content);

internal sealed record ErrorJson(string? Message = null);

internal sealed record CreateRefRequest(string Ref, string Sha);

internal sealed record PutContentRequest(string Message, string Content, string Branch, string? Sha);

internal sealed record CreatePullRequestRequest(string Title, string Body, string Head, string Base);

internal sealed record BodyRequest(string Body);

internal sealed record ReactionRequest(string Content);
