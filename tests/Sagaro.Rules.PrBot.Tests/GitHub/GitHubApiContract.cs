using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Tests.Infrastructure;

namespace Sagaro.Rules.PrBot.Tests.GitHub;

/// <summary>
/// What every <see cref="IGitHubApi"/> adapter must do. The fake runs it directly; the REST adapter runs it against
/// <see cref="GitHubRestStub"/>. Each test seeds the backing fake, then acts and asserts only through the adapter.
/// </summary>
public abstract class GitHubApiContract
{
    protected static readonly GitHubRepo Repo = new(48151623, "contoso", "orders");

    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    protected static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Given_a_file_on_a_branch_When_read_at_the_branch_Then_its_text_comes_back()
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<RepoFile> file = await api.GetFileAsync(Repo, "src/App.cs", "feature/x", Cancel);

        file.Value.ShouldNotBeNull().Text.ShouldBe("class App { int X; }\n");
    }

    [Fact]
    public async Task Given_a_file_changed_later_When_read_at_an_older_commit_Then_the_old_text_comes_back()
    {
        (IGitHubApi api, string mainSha) = Arrange();

        GitHubResult<RepoFile> file = await api.GetFileAsync(Repo, "src/App.cs", mainSha, Cancel);

        file.Value.ShouldNotBeNull().Text.ShouldBe("class App { }\n");
    }

    [Fact]
    public async Task Given_a_missing_file_When_read_Then_the_result_is_not_found()
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<RepoFile> file = await api.GetFileAsync(Repo, "src/Nope.cs", "main", Cancel);

        file.Error.ShouldNotBeNull().Kind.ShouldBe(GitHubErrorKind.NotFound);
    }

    [Fact]
    public async Task Given_a_folder_When_listed_Then_its_files_and_subfolders_come_back()
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<IReadOnlyList<RepoEntry>> entries = await api.ListDirectoryAsync(Repo, ".sagaro/rules", "main", Cancel);

        entries.Value.ShouldNotBeNull().Select(e => (e.Name, e.Path, e.IsFile)).ShouldBe(
            [("SR0001-no-sleep.yaml", ".sagaro/rules/SR0001-no-sleep.yaml", true), ("legacy", ".sagaro/rules/legacy", false)],
            ignoreOrder: true);
    }

    [Fact]
    public async Task Given_a_missing_folder_When_listed_Then_the_result_is_not_found()
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<IReadOnlyList<RepoEntry>> entries = await api.ListDirectoryAsync(Repo, "nothing/here", "main", Cancel);

        entries.Error.ShouldNotBeNull().Kind.ShouldBe(GitHubErrorKind.NotFound);
    }

    [Fact]
    public async Task Given_a_pull_request_When_fetched_Then_its_head_and_base_refs_come_back()
    {
        (IGitHubApi api, string mainSha) = Arrange();

        GitHubResult<PullRequestInfo> pull = await api.GetPullRequestAsync(Repo, 7, Cancel);

        PullRequestInfo info = pull.Value.ShouldNotBeNull();
        (info.Title, info.Head.Name, info.Base.Name, info.Base.Sha, info.Merged).ShouldBe(("Add X", "feature/x", "main", mainSha, false));
    }

    [Fact]
    public async Task Given_no_such_pull_request_When_fetched_Then_the_result_is_not_found()
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<PullRequestInfo> pull = await api.GetPullRequestAsync(Repo, 999, Cancel);

        pull.Error.ShouldNotBeNull().Kind.ShouldBe(GitHubErrorKind.NotFound);
    }

    [Fact]
    public async Task Given_branches_When_listed_by_prefix_Then_only_matching_branches_come_back()
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<IReadOnlyList<GitRef>> branches = await api.ListBranchesAsync(Repo, "feature/", Cancel);

        branches.Value.ShouldNotBeNull().Select(b => b.Name).ShouldBe(["feature/x"]);
    }

    [Fact]
    public async Task Given_a_branch_When_deleted_Then_it_is_gone()
    {
        (IGitHubApi api, string mainSha) = Arrange();
        GitHubResult<GitRef> branch = await api.CreateBranchAsync(Repo, "sagaro-rules/SR0002-x", mainSha, Cancel);

        (await api.DeleteBranchAsync(Repo, branch.Value!, Cancel)).IsSuccess.ShouldBeTrue();

        (await api.ListBranchesAsync(Repo, "sagaro-rules/", Cancel)).Value.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_new_branch_from_a_commit_When_read_Then_it_has_that_commit_s_files()
    {
        (IGitHubApi api, string mainSha) = Arrange();

        await api.CreateBranchAsync(Repo, "sagaro-rules/SR0002-x", mainSha, Cancel);

        (await api.GetFileAsync(Repo, "README.md", "sagaro-rules/SR0002-x", Cancel)).Value.ShouldNotBeNull().Text.ShouldBe("# Orders\n");
    }

    [Fact]
    public async Task Given_an_existing_branch_When_created_again_Then_the_result_is_a_conflict()
    {
        (IGitHubApi api, string mainSha) = Arrange();

        GitHubResult<GitRef> created = await api.CreateBranchAsync(Repo, "feature/x", mainSha, Cancel);

        created.Error.ShouldNotBeNull().Kind.ShouldBe(GitHubErrorKind.Conflict);
    }

    [Fact]
    public async Task Given_a_new_file_put_on_a_branch_When_read_Then_the_branch_has_it_and_the_base_does_not()
    {
        (IGitHubApi api, string mainSha) = Arrange();
        await api.CreateBranchAsync(Repo, "rules", mainSha, Cancel);

        GitHubResult<FileCommit> commit = await api.PutFileAsync(Repo, "rules", ".sagaro/rules/SR0002-y.yaml", "id: SR0002\n", "feat(rules): add SR0002", Cancel);

        commit.IsSuccess.ShouldBeTrue();
        (await api.GetFileAsync(Repo, ".sagaro/rules/SR0002-y.yaml", "rules", Cancel)).Value.ShouldNotBeNull().Text.ShouldBe("id: SR0002\n");
        (await api.GetFileAsync(Repo, ".sagaro/rules/SR0002-y.yaml", "main", Cancel)).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task Given_an_existing_file_When_put_again_Then_it_is_updated()
    {
        (IGitHubApi api, _) = Arrange();

        await api.PutFileAsync(Repo, "feature/x", "README.md", "# Orders, updated\n", "docs: update", Cancel);

        (await api.GetFileAsync(Repo, "README.md", "feature/x", Cancel)).Value.ShouldNotBeNull().Text.ShouldBe("# Orders, updated\n");
    }

    [Fact]
    public async Task Given_a_branch_with_a_change_When_a_pull_request_is_opened_Then_it_gets_the_next_number_and_can_be_fetched()
    {
        (IGitHubApi api, string mainSha) = Arrange();
        await api.CreateBranchAsync(Repo, "rules", mainSha, Cancel);
        await api.PutFileAsync(Repo, "rules", "a.txt", "a\n", "add a", Cancel);

        GitHubResult<PullRequestInfo> opened = await api.OpenPullRequestAsync(Repo, new NewPullRequest("feat(rules): add SR0002", "Body", "rules", "main"), Cancel);

        PullRequestInfo pull = opened.Value.ShouldNotBeNull();
        pull.Number.ShouldBe(8);
        GitHubResult<PullRequestInfo> fetched = await api.GetPullRequestAsync(Repo, 8, Cancel);
        (fetched.Value!.Title, fetched.Value.Body, fetched.Value.Head.Name, fetched.Value.Base.Name).ShouldBe(("feat(rules): add SR0002", "Body", "rules", "main"));
    }

    [Fact]
    public async Task Given_a_review_comment_When_replied_to_Then_the_reply_is_listed_on_the_pull_request()
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<ReviewComment> reply = await api.ReplyToReviewCommentAsync(Repo, 7, 501, "Opened #8.", Cancel);

        reply.Value.ShouldNotBeNull().InReplyToId.ShouldBe(501);
        IReadOnlyList<ReviewComment> comments = (await api.ListReviewCommentsAsync(Repo, 7, Cancel)).Value!;
        comments.ShouldContain(c => c.Body == "Opened #8." && c.InReplyToId == 501);
    }

    [Fact]
    public async Task Given_no_such_review_comment_When_replied_to_Then_the_result_is_not_found()
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<ReviewComment> reply = await api.ReplyToReviewCommentAsync(Repo, 7, 404404, "Hello", Cancel);

        reply.Error.ShouldNotBeNull().Kind.ShouldBe(GitHubErrorKind.NotFound);
    }

    [Theory]
    [InlineData(ReactionContent.Eyes)]
    [InlineData(ReactionContent.Rocket)]
    [InlineData(ReactionContent.Confused)]
    [InlineData(ReactionContent.PlusOne)]
    public async Task Given_a_review_comment_When_reacted_to_Then_the_reaction_is_added(ReactionContent content)
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<ReactionContent> reaction = await api.AddReactionAsync(Repo, 501, content, Cancel);

        reaction.Value.ShouldBe(content);
    }

    [Fact]
    public async Task Given_no_such_review_comment_When_reacted_to_Then_the_result_is_not_found()
    {
        (IGitHubApi api, _) = Arrange();

        GitHubResult<ReactionContent> reaction = await api.AddReactionAsync(Repo, 404404, ReactionContent.Eyes, Cancel);

        reaction.Error.ShouldNotBeNull().Kind.ShouldBe(GitHubErrorKind.NotFound);
    }

    [Fact]
    public async Task Given_review_comments_When_listed_for_a_pull_request_Then_they_come_back_oldest_first_with_their_lines()
    {
        (IGitHubApi api, _) = Arrange();

        IReadOnlyList<ReviewComment> comments = (await api.ListReviewCommentsAsync(Repo, 7, Cancel)).Value.ShouldNotBeNull();

        comments.Select(c => (c.Id, c.PullRequestNumber, c.User.Login, c.StartLine, c.Line)).ShouldBe([(501L, 7, "alice", (int?)3, (int?)4), (502L, 7, "bob", null, 1)]);
    }

    [Fact]
    public async Task Given_review_comments_When_listed_since_a_date_Then_older_ones_are_left_out()
    {
        (IGitHubApi api, _) = Arrange();

        IReadOnlyList<ReviewComment> comments = (await api.ListReviewCommentsSinceAsync(Repo, Now.AddDays(-7), Cancel)).Value.ShouldNotBeNull();

        comments.Select(c => c.Id).ShouldBe([502L]);
    }

    protected abstract IGitHubApi CreateAdapter(FakeGitHubApi backing, TimeProvider time);

    private (IGitHubApi Api, string MainSha) Arrange()
    {
        ManualTimeProvider time = new(Now);
        FakeGitHubApi backing = new(time);
        backing.AddRepository("contoso", "orders");
        string mainSha = backing.Commit("contoso", "orders", "main", new Dictionary<string, string>
        {
            ["README.md"] = "# Orders\n",
            ["src/App.cs"] = "class App { }\n",
            [".sagaro/rules/SR0001-no-sleep.yaml"] = "id: SR0001\nmatch: \"System.Threading.Thread.Sleep($ms$)\"\n",
            [".sagaro/rules/legacy/SR0100-old.yaml"] = "id: SR0100\n",
        });
        backing.Commit("contoso", "orders", "feature/x", new Dictionary<string, string> { ["src/App.cs"] = "class App { int X; }\n" }, from: "main");
        backing.AddPullRequest("contoso", "orders", 7, "Add X", "feature/x", "main");
        backing.AddReviewComment("contoso", "orders", Comment(501, "alice", Now.AddDays(-10), startLine: 3, line: 4));
        backing.AddReviewComment("contoso", "orders", Comment(502, "bob", Now.AddDays(-1), startLine: null, line: 1));
        return (CreateAdapter(backing, time), mainSha);
    }

    private static ReviewComment Comment(long id, string login, DateTimeOffset createdAt, int? startLine, int line) => new(
        id,
        7,
        "Looks off.",
        "src/App.cs",
        line,
        startLine,
        line,
        startLine,
        "RIGHT",
        "feature-sha",
        "feature-sha",
        new Uri($"https://github.com/contoso/orders/pull/7#discussion_r{id}"),
        new GitHubUser(login, "User"),
        null,
        createdAt);
}
