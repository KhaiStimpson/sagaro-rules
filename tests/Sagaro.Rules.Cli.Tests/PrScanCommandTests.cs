using Sagaro.Rules.Cli.PrScan;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

public sealed class PrScanCommandTests : IDisposable
{
    private static readonly string Recorded = Path.Combine(AppContext.BaseDirectory, "Recorded", "github-review-comments.json");

    private readonly string _repo = Directory.CreateTempSubdirectory("sagaro-prscan-").FullName;

    public void Dispose() => Directory.Delete(_repo, recursive: true);

    [Fact]
    public async Task Given_recorded_review_comments_When_scanning_Then_the_repeated_fix_is_clustered_with_its_reviewers()
    {
        CliResult result = await SagaroCli.RunAsync(_repo, "pr-scan", "--input", Recorded);

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("1 fix keeps coming back (6 review comments, 5 with suggestions).");
        result.Output.ShouldContain("1. Suggested 4 times by 3 reviewers. Create a rule?");
        result.Output.ShouldContain("string.IsNullOrWhiteSpace($name$)  ->  $name$.IsBlank()");
        result.Output.ShouldContain("PRs: #12, #15, #19, #23.");
    }

    [Fact]
    public async Task Given_a_minimum_of_one_When_scanning_Then_one_off_suggestions_are_listed_too()
    {
        CliResult result = await SagaroCli.RunAsync(_repo, "pr-scan", "--input", Recorded, "--min-count", "1");

        result.Output.ShouldContain("2. Suggested 1 time by 1 reviewer.");
    }

    [Fact]
    public async Task Given_a_cluster_When_creating_it_Then_a_repo_rule_is_written()
    {
        Directory.CreateDirectory(Path.Combine(_repo, ".sagaro", "rules"));

        CliResult result = await SagaroCli.RunAsync(_repo, "pr-scan", "--input", Recorded, "--create", "1");

        result.ExitCode.ShouldBe(ExitCodes.Ok, result.ToString());
        result.Output.ShouldStartWith("Created SR0001 in .sagaro/rules/SR0001-");
        string rule = File.ReadAllText(Directory.GetFiles(Path.Combine(_repo, ".sagaro", "rules")).Single());
        rule.ShouldContain("replace: \"$name$.IsBlank()\"");
    }

    [Fact]
    public async Task Given_neither_input_nor_github_When_scanning_Then_it_is_a_usage_error()
    {
        CliResult result = await SagaroCli.RunAsync(_repo, "pr-scan");

        result.ExitCode.ShouldBe(ExitCodes.UsageError);
    }

    [Theory]
    [InlineData("2025-12-31")]
    [InlineData("2025-12-31", CliApp.NoStoreOption)]
    [InlineData("2026-02-01", "--since", "2026-02-01T00:00:00Z")]
    public async Task Given_a_fixed_clock_When_scanning_github_Then_since_defaults_to_90_days_ago_in_utc(string since, params string[] options)
    {
        using StringWriter error = new();
        CliEnvironment env = new(TextWriter.Null, error, _repo) { TimeProvider = new ManualTimeProvider(new DateTimeOffset(2026, 3, 31, 23, 30, 0, TimeSpan.Zero)) };

        // Already cancelled, so the command says what it will fetch but sends nothing to GitHub.
        await CliApp.RunAsync(["pr-scan", "--github", "contoso/shop", .. options], env, new CancellationToken(canceled: true));

        error.ToString().ShouldContain($"Fetching review comments of contoso/shop PRs merged since {since}...");
    }

    [Fact]
    public void Given_a_diff_hunk_When_taking_the_commented_lines_Then_the_last_new_side_lines_are_returned() =>
        PrScanner.CommentedLines("@@ -1,3 +1,4 @@\n a\n-b\n+c\n d", 2).ShouldBe("c\nd");

    [Fact]
    public void Given_a_comment_url_When_reading_its_pull_request_Then_the_number_comes_from_the_url() =>
        new ReviewComment { PullRequestUrl = "https://api.github.com/repos/contoso/shop/pulls/42" }.PullRequest.ShouldBe(42);
}
