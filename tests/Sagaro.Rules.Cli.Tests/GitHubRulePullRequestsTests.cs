using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>
/// What <c>promote --pr</c> does with git, against a bare repo on disk as <c>origin</c>. The GitHub CLI is git itself
/// (<c>SAGARO_GH</c>), with an alias named <c>pr</c> that writes its arguments down, so nothing reaches GitHub.
/// </summary>
[Trait("Category", "Integration")]
public sealed class GitHubRulePullRequestsTests : IAsyncLifetime
{
    private const string RulePath = ".sagaro/rules/SR0004-no-beep.yaml";
    private const string Branch = "sagaro-rules/SR0004-no-beep";
    private const string Content = "id: SR0004\ntitle: \"No Beep\"\n";
    private const string Title = "feat(rules): add SR0004 No Beep";
    private const string Body = "**SR0004 flags** \"beeps\"\n\nRules are code.\n";

    private readonly string _origin = Directory.CreateTempSubdirectory("sagaro-origin-").FullName;
    private readonly string _ghArguments = Path.Combine(Path.GetTempPath(), "sagaro-gh-" + Guid.NewGuid().ToString("N") + ".txt");
    private FixtureRepo? _repo;

    private FixtureRepo Repo => _repo ?? throw new InvalidOperationException("Not initialized.");

    public async ValueTask InitializeAsync()
    {
        _repo = await FixtureRepo.CreateAsync("Shop", restore: false);
        await _repo.InitGitAsync(_origin);
        (await ChildProcess.GitAsync(_origin, "init", "-q", "--bare")).ExitCode.ShouldBe(0);
        await GitAsync("config", "user.name", "test");
        await GitAsync("config", "user.email", "test@example.com");
        await GitAsync("config", "commit.gpgsign", "false");
        await GitAsync("push", "-q", "origin", "main", "main:develop");
        await GhAnswersAsync("echo Creating pull request; echo https://github.com/contoso/shop/pull/7");
        Environment.SetEnvironmentVariable("SAGARO_GH", "git");
    }

    public async ValueTask DisposeAsync()
    {
        Environment.SetEnvironmentVariable("SAGARO_GH", null);
        File.Delete(_ghArguments);
        await Repo.DisposeAsync();
        try
        {
            Directory.Delete(_origin, recursive: true);
        }
        catch (UnauthorizedAccessException)
        {
            // Git makes its object files read-only, which Windows won't delete; temp is cleaned up eventually.
        }
    }

    [Theory]
    [InlineData(null, null, "main")]
    [InlineData(null, "develop", "develop")]
    [InlineData("develop", null, "develop")]
    public async Task Given_a_rule_When_opening_its_pr_Then_one_commit_on_the_base_branch_is_pushed_and_the_checkout_is_untouched(string? baseBranch, string? originHead, string expectedBase)
    {
        if (originHead is not null)
        {
            await GitAsync("remote", "set-head", "origin", originHead);
        }

        (string? url, string? error) = await OpenAsync(baseBranch);

        error.ShouldBeNull();
        url.ShouldBe("https://github.com/contoso/shop/pull/7");
        (await File.ReadAllTextAsync(_ghArguments, TestContext.Current.CancellationToken))
            .ShouldBe($"[create][--base][{expectedBase}][--head][{Branch}][--title][{Title}][--body][{Body}]");
        (await GitAsync("ls-remote", "--heads", "origin", Branch)).ShouldContain("refs/heads/" + Branch);
        (await GitAsync("log", "--format=%s", $"origin/{expectedBase}..origin/{Branch}")).ShouldBe(Title);
        (await GitAsync("diff", "--name-status", $"origin/{expectedBase}", $"origin/{Branch}")).ShouldBe("A\t" + RulePath);
        (await GitAsync("show", $"origin/{Branch}:{RulePath}")).ShouldBe(Content.TrimEnd());
        await CheckoutShouldBeUntouchedAsync();
    }

    [Fact]
    public async Task Given_a_base_branch_origin_doesnt_have_When_opening_a_pr_Then_the_failed_fetch_is_the_error()
    {
        (string? url, string? error) = await OpenAsync("nope");

        url.ShouldBeNull();
        error.ShouldNotBeNull().ShouldStartWith("git fetch origin nope failed: ");
        File.Exists(_ghArguments).ShouldBeFalse();
    }

    [Fact]
    public async Task Given_the_branch_already_exists_When_opening_a_pr_Then_the_error_names_it_and_nothing_is_pushed()
    {
        await GitAsync("branch", Branch);

        (string? url, string? error) = await OpenAsync("main");

        url.ShouldBeNull();
        error.ShouldNotBeNull().ShouldStartWith($"Couldn't make the branch {Branch}: ");
        (await GitAsync("ls-remote", "--heads", "origin", Branch)).ShouldBeEmpty();
        File.Exists(_ghArguments).ShouldBeFalse();
    }

    [Fact]
    public async Task Given_origin_refuses_the_push_When_opening_a_pr_Then_the_failed_push_is_the_error_and_the_worktree_is_removed()
    {
        await GitAsync("config", "remote.origin.pushurl", Path.Combine(_origin, "missing"));

        (string? url, string? error) = await OpenAsync("main");

        url.ShouldBeNull();
        error.ShouldNotBeNull().ShouldStartWith("git push failed: ");
        File.Exists(_ghArguments).ShouldBeFalse();
        await CheckoutShouldBeUntouchedAsync();
    }

    [Theory]
    [InlineData("git", "not logged in")]
    [InlineData("sagaro-no-such-tool", "sagaro-no-such-tool couldn't be started: ")]
    public async Task Given_gh_fails_or_is_missing_When_opening_a_pr_Then_the_error_says_the_branch_is_pushed(string gh, string reason)
    {
        await GhAnswersAsync("echo not logged in >&2; exit 4");
        Environment.SetEnvironmentVariable("SAGARO_GH", gh);

        (string? url, string? error) = await OpenAsync("main");

        url.ShouldBeNull();
        error.ShouldNotBeNull().ShouldStartWith($"The branch {Branch} is pushed, but gh pr create failed: {reason}");
        (await GitAsync("ls-remote", "--heads", "origin", Branch)).ShouldContain("refs/heads/" + Branch);
        await CheckoutShouldBeUntouchedAsync();
    }

    private Task<(string? Url, string? Error)> OpenAsync(string? baseBranch) =>
        new GitHubRulePullRequests().OpenAsync(new RulePullRequest(Repo.Root, RulePath, Content, Branch, Title, Body, baseBranch), TestContext.Current.CancellationToken);

    private async Task CheckoutShouldBeUntouchedAsync()
    {
        (await GitAsync("branch", "--show-current")).ShouldBe("main");
        (await GitAsync("status", "--porcelain")).ShouldBeEmpty();
        (await GitAsync("worktree", "list", "--porcelain")).Split('\n').Count(l => l.StartsWith("worktree ", StringComparison.Ordinal)).ShouldBe(1);
    }

    /// <summary>The fake <c>gh pr</c>: records its arguments, then runs <paramref name="script"/>.</summary>
    private Task<string> GhAnswersAsync(string script) =>
        GitAsync("config", "alias.pr", $"!f() {{ printf '[%s]' \"$@\" > '{_ghArguments.Replace('\\', '/')}'; {script}; }}; f");

    private async Task<string> GitAsync(params string[] arguments)
    {
        (int exitCode, string output) = await Repo.GitAsync(arguments);
        exitCode.ShouldBe(0, output);
        return output.ReplaceLineEndings("\n").TrimEnd();
    }
}
