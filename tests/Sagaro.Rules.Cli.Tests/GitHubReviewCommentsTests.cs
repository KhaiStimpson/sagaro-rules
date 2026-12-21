using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Sagaro.Rules.Cli.PrScan;

namespace Sagaro.Rules.Cli.Tests;

/// <summary><c>pr-scan --github</c>'s requests, answered from memory: which pages it asks for and when it stops.</summary>
public sealed class GitHubReviewCommentsTests
{
    private const string PullsPage = "/repos/contoso/shop/pulls?state=closed&sort=updated&direction=desc&per_page=100&page=";
    private static readonly DateTimeOffset Since = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Given_full_pages_of_pulls_and_comments_When_fetching_Then_it_reads_on_until_a_short_page()
    {
        FakeGitHub github = new()
        {
            [PullsPage + 1] = [Pull(7, merged: "2026-06-20"), .. Enumerable.Range(100, 99).Select(n => Pull(n, merged: null))],
            [PullsPage + 2] = [Pull(8, merged: "2026-06-10")],
            [CommentsPage(7, 1)] = Comments(1, 100),
            [CommentsPage(7, 2)] = Comments(101, 1),
            [CommentsPage(8, 1)] = Comments(102, 2),
        };

        JsonArray comments = await FetchAsync(github);

        github.Requests.ShouldBe([PullsPage + 1, CommentsPage(7, 1), CommentsPage(7, 2), PullsPage + 2, CommentsPage(8, 1)]);
        comments.Select(c => c!["id"]!.GetValue<int>()).ShouldBe(Enumerable.Range(1, 103));
    }

    [Fact]
    public async Task Given_a_full_page_that_reaches_pulls_updated_before_the_date_When_fetching_Then_it_asks_for_no_more_pulls()
    {
        FakeGitHub github = new()
        {
            [PullsPage + 1] =
            [
                Pull(7, merged: "2026-06-20"),
                Pull(8, merged: "2026-05-31", updated: "2026-06-19"),
                .. Enumerable.Range(100, 98).Select(n => Pull(n, merged: "2026-05-01", updated: "2026-05-01")),
            ],
            [CommentsPage(7, 1)] = Comments(1, 1),
        };

        JsonArray comments = await FetchAsync(github);

        github.Requests.ShouldBe([PullsPage + 1, CommentsPage(7, 1)]);
        comments.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Given_exactly_full_pages_When_fetching_Then_an_empty_page_ends_them()
    {
        FakeGitHub github = new()
        {
            [PullsPage + 1] = [Pull(7, merged: "2026-06-20"), .. Enumerable.Range(100, 99).Select(n => Pull(n, merged: null))],
            [PullsPage + 2] = [],
            [CommentsPage(7, 1)] = Comments(1, 100),
            [CommentsPage(7, 2)] = [],
        };

        JsonArray comments = await FetchAsync(github);

        github.Requests.ShouldBe([PullsPage + 1, CommentsPage(7, 1), CommentsPage(7, 2), PullsPage + 2]);
        comments.Count.ShouldBe(100);
    }

    [Fact]
    public async Task Given_github_refuses_When_fetching_Then_the_error_has_the_status_the_url_and_githubs_answer()
    {
        HttpRequestException error = await Should.ThrowAsync<HttpRequestException>(() => FetchAsync(new FakeGitHub()));

        error.Message.ShouldBe("GitHub answered 404 for " + PullsPage[1..] + "1: {\"message\":\"Not Found\"}");
    }

    [Theory]
    [InlineData("secret", "Bearer secret")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Given_a_token_or_none_When_creating_the_client_Then_only_a_real_token_is_sent_to_githubs_api(string? token, string? authorization)
    {
        using HttpClient http = GitHubReviewComments.CreateClient(token);

        http.DefaultRequestHeaders.Authorization?.ToString().ShouldBe(authorization);
        http.BaseAddress.ShouldBe(new Uri("https://api.github.com/"));
    }

    private static async Task<JsonArray> FetchAsync(FakeGitHub github)
    {
        using HttpClient http = new(github) { BaseAddress = new Uri("https://github.invalid/") };
        return await new GitHubReviewComments(http).FetchAsync("contoso/shop", Since, TestContext.Current.CancellationToken);
    }

    private static string CommentsPage(int pull, int page) => string.Create(CultureInfo.InvariantCulture, $"/repos/contoso/shop/pulls/{pull}/comments?per_page=100&page={page}");

    private static JsonObject Pull(int number, string? merged, string updated = "2026-06-20") => new()
    {
        ["number"] = number,
        ["merged_at"] = merged is null ? null : merged + "T12:00:00Z",
        ["updated_at"] = updated + "T12:00:00Z",
    };

    private static JsonArray Comments(int firstId, int count) => [.. Enumerable.Range(firstId, count).Select(id => new JsonObject { ["id"] = id })];

    /// <summary>Answers the pages it was given (404 for any other) and records what was asked for.</summary>
    private sealed class FakeGitHub : HttpMessageHandler
    {
        private readonly Dictionary<string, JsonArray> _pages = new(StringComparer.Ordinal);

        public List<string> Requests { get; } = [];

        public JsonArray this[string url]
        {
            set => _pages[url] = value;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string url = request.RequestUri!.PathAndQuery;
            Requests.Add(url);
            return Task.FromResult(_pages.TryGetValue(url, out JsonArray? page)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page.ToJsonString()) }
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"message\":\"Not Found\"}") });
        }
    }
}
