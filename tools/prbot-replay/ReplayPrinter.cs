using System.Globalization;
using System.Text.Json;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Testing;

namespace Sagaro.Rules.PrBot.Replay;

/// <summary>Prints a replay as plain text: the answer (what the bot did) first, then the evidence (file, PR, reply).</summary>
internal sealed class ReplayPrinter(TextWriter output)
{
    private const int Width = 100;

    public void Header(string seed)
    {
        output.WriteLine("Sagaro Rules PR bot: replay");
        output.WriteLine("In-process test server and a fake GitHub seeded from " + seed + ". Nothing is sent to GitHub.");
        output.WriteLine();
    }

    public void Step(int number, string file, string eventName, string json)
    {
        output.WriteLine(Rule($"{number.ToString(CultureInfo.InvariantCulture)}. {file}"));
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (eventName == "pull_request_review_comment" && root.TryGetProperty("comment", out JsonElement comment))
        {
            string line = comment.GetProperty("line").ValueKind == JsonValueKind.Number ? comment.GetProperty("line").GetInt32().ToString(CultureInfo.InvariantCulture) : "?";
            output.WriteLine($"{Login(comment.GetProperty("user"))} commented on {comment.GetProperty("path").GetString()} line {line} of #{root.GetProperty("pull_request").GetProperty("number").GetInt32()}:");
            Block(comment.GetProperty("body").GetString() ?? "");
        }
        else if (eventName == "pull_request" && root.TryGetProperty("pull_request", out JsonElement pull))
        {
            bool merged = pull.TryGetProperty("merged", out JsonElement m) && m.ValueKind == JsonValueKind.True;
            output.WriteLine($"#{pull.GetProperty("number").GetInt32()} \"{pull.GetProperty("title").GetString()}\" was {root.GetProperty("action").GetString()}"
                + (merged ? $" and merged into {pull.GetProperty("base").GetProperty("ref").GetString()}." : " without merging."));
        }
        else
        {
            output.WriteLine($"GitHub sent a {eventName} event.");
        }

        output.WriteLine();
    }

    public void Result(HttpResponseMessage response, string deliveryId, string outcome, IReadOnlyList<FakeGitHubActivity> activity)
    {
        Field("Webhook", $"{(int)response.StatusCode} {response.StatusCode} (signed, delivery {deliveryId[..8]})");
        Field("Bot", outcome);
        foreach (FakeGitHubActivity item in activity)
        {
            switch (item.Kind)
            {
                case FakeGitHubActivityKind.BranchCreated:
                    Field("Branch", $"{item.Branch} (from {item.Sha![..7]})");
                    break;
                case FakeGitHubActivityKind.FileCommitted:
                    Field("Commit", item.Message!);
                    Field("File", item.Path!);
                    Block(item.Text!);
                    break;
                case FakeGitHubActivityKind.PullRequestOpened:
                    PullRequestInfo pull = item.PullRequest!;
                    Field($"PR #{pull.Number}", $"{pull.Title}  ({pull.Head.Name} -> {pull.Base.Name})");
                    Block(pull.Body);
                    break;
                case FakeGitHubActivityKind.Replied:
                    Field("Reply", $"on review comment {item.CommentId}");
                    Block(item.Text!);
                    break;
            }
        }

        List<string> reactions = [.. activity.Where(a => a.Kind == FakeGitHubActivityKind.Reacted).Select(a => a.Reaction!.Value.ApiName())];
        if (reactions.Count > 0)
        {
            Field("Reactions", string.Join(", ", reactions));
        }

        if (activity.Count == 0)
        {
            Field("GitHub", "no changes");
        }

        output.WriteLine();
    }

    public void Footer() => output.WriteLine(Rule("done"));

    private static string Login(JsonElement user) => user.GetProperty("login").GetString() ?? "someone";

    private static string Rule(string title) => "== " + title + " " + new string('=', Math.Max(3, Width - title.Length - 4));

    private void Field(string name, string value) => output.WriteLine($"{name,-10}{value}");

    private void Block(string text)
    {
        foreach (string line in text.TrimEnd('\n').Split('\n'))
        {
            output.WriteLine("          | " + line);
        }
    }
}
