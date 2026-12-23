using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sagaro.Rules.Cli.PrScan;

/// <summary>
/// Fetches the review comments of a repo's pull requests merged since a date, with the GitHub REST API
/// (<c>GET /repos/{owner}/{repo}/pulls?state=closed</c>, then <c>/pulls/{n}/comments</c>, 100 per page).
/// The token comes from <c>GITHUB_TOKEN</c>. Returns the comments as one JSON array, the same format <c>--input</c> reads.
/// </summary>
internal sealed class GitHubReviewComments(HttpClient http)
{
    private const string Api = "https://api.github.com/";

    public static HttpClient CreateClient(string? token)
    {
#pragma warning disable SR5020 // The CLI has no dependency injection: this is the one client pr-scan makes, once per run.
        HttpClient http = new() { BaseAddress = new Uri(Api) };
#pragma warning restore SR5020
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("sagaro-rules", "1"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        if (!string.IsNullOrEmpty(token))
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return http;
    }

    public async Task<JsonArray> FetchAsync(string ownerRepo, DateTimeOffset since, CancellationToken cancellationToken)
    {
        JsonArray all = [];
        for (int page = 1; ; page++)
        {
            JsonArray pulls = await GetArrayAsync($"repos/{ownerRepo}/pulls?state=closed&sort=updated&direction=desc&per_page=100&page={page}", cancellationToken);
            if (pulls.Count == 0)
            {
                break;
            }

            bool older = false;
            foreach (JsonNode? pull in pulls)
            {
                if (Date(pull?["updated_at"]) is { } updated && updated < since)
                {
                    older = true;
                    continue;
                }

                if (Date(pull?["merged_at"]) is not { } merged || merged < since || pull?["number"]?.GetValue<int>() is not { } number)
                {
                    continue;
                }

                for (int commentPage = 1; ; commentPage++)
                {
                    JsonArray comments = await GetArrayAsync($"repos/{ownerRepo}/pulls/{number}/comments?per_page=100&page={commentPage}", cancellationToken);
                    foreach (JsonNode? comment in comments)
                    {
                        all.Add(comment?.DeepClone());
                    }

                    if (comments.Count < 100)
                    {
                        break;
                    }
                }
            }

            if (older || pulls.Count < 100)
            {
                break;
            }
        }

        return all;
    }

    private async Task<JsonArray> GetArrayAsync(string url, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await http.GetAsync(new Uri(url, UriKind.Relative), cancellationToken);
        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"GitHub answered {(int)response.StatusCode} for {url}: {body}");
        }

        return JsonNode.Parse(body) as JsonArray ?? [];
    }

    private static DateTimeOffset? Date(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out string? text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset date) ? date : null;

    public static string Serialize(JsonArray comments) => comments.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
}
