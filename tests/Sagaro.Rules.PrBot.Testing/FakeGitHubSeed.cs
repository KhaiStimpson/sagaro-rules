using System.Text.Json;
using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Testing;

/// <summary>
/// Loads repos into a <see cref="FakeGitHubApi"/> from JSON: <c>repositories[]</c> with <c>owner</c>, <c>name</c>,
/// <c>commits[]</c> (<c>branch</c>, optional <c>from</c> and <c>sha</c>, <c>files</c>: path → text or array of lines),
/// <c>pullRequests[]</c> and <c>reviewComments[]</c> (GitHub's REST shape).
/// </summary>
public static class FakeGitHubSeed
{
    public static void Apply(FakeGitHubApi github, string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        foreach (JsonElement repo in document.RootElement.GetProperty("repositories").EnumerateArray())
        {
            string owner = repo.GetProperty("owner").GetString()!;
            string name = repo.GetProperty("name").GetString()!;
            github.AddRepository(owner, name, OptionalString(repo, "defaultBranch") ?? "main");
            foreach (JsonElement commit in Array(repo, "commits"))
            {
                Dictionary<string, string> files = new(StringComparer.Ordinal);
                foreach (JsonProperty file in commit.GetProperty("files").EnumerateObject())
                {
                    files[file.Name] = file.Value.ValueKind == JsonValueKind.Array
                        ? string.Join("\n", file.Value.EnumerateArray().Select(l => l.GetString())) + "\n"
                        : file.Value.GetString()!;
                }

                github.Commit(owner, name, commit.GetProperty("branch").GetString()!, files, OptionalString(commit, "from"), OptionalString(commit, "sha"));
            }

            foreach (JsonElement pull in Array(repo, "pullRequests"))
            {
                github.AddPullRequest(
                    owner,
                    name,
                    pull.GetProperty("number").GetInt32(),
                    pull.GetProperty("title").GetString()!,
                    pull.GetProperty("head").GetString()!,
                    pull.GetProperty("base").GetString()!,
                    pull.TryGetProperty("merged", out JsonElement merged) && merged.GetBoolean(),
                    OptionalString(pull, "body") ?? "");
            }

            foreach (JsonElement comment in Array(repo, "reviewComments"))
            {
                github.AddReviewComment(owner, name, comment.Deserialize<ReviewCommentJson>(GitHubJson.Options)!.ToModel());
            }
        }
    }

    private static List<JsonElement> Array(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement array) ? [.. array.EnumerateArray()] : [];

    private static string? OptionalString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
