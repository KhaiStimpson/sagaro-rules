using Sagaro.Rules.PrBot.Mining;

namespace Sagaro.Rules.PrBot.Tests.Mining;

/// <summary>What every <see cref="ISuggestionStore"/> must do; run against the in-memory and the JSON file store.</summary>
public abstract class SuggestionStoreContract
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Given_added_suggestions_When_listed_for_their_repo_Then_they_come_back_oldest_first()
    {
        ISuggestionStore store = CreateStore();
        await store.AddAsync([Suggestion(2, "contoso/orders", hour: 10), Suggestion(1, "contoso/orders", hour: 9)], Cancel);

        IReadOnlyList<StoredSuggestion> listed = await store.ListAsync("contoso/orders", Cancel);

        listed.Select(s => s.CommentId).ShouldBe([1L, 2L]);
    }

    [Fact]
    public async Task Given_suggestions_in_two_repos_When_one_repo_is_listed_Then_only_its_suggestions_come_back()
    {
        ISuggestionStore store = CreateStore();
        await store.AddAsync([Suggestion(1, "contoso/orders"), Suggestion(2, "contoso/billing")], Cancel);

        IReadOnlyList<StoredSuggestion> listed = await store.ListAsync("Contoso/Orders", Cancel);

        listed.ShouldHaveSingleItem().CommentId.ShouldBe(1);
    }

    [Fact]
    public async Task Given_a_suggestion_already_stored_When_added_again_Then_it_is_kept_once()
    {
        ISuggestionStore store = CreateStore();
        await store.AddAsync([Suggestion(1, "contoso/orders")], Cancel);

        await store.AddAsync([Suggestion(1, "contoso/orders")], Cancel);

        (await store.ListAsync("contoso/orders", Cancel)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Given_a_cluster_marked_proposed_When_checked_Then_it_was_proposed_for_that_repo_only()
    {
        ISuggestionStore store = CreateStore();

        await store.MarkProposedAsync("contoso/orders", "$p1$.Where($p2$).FirstOrDefault()\n=>\n$p1$.FirstOrDefault($p2$)", Cancel);

        (await store.WasProposedAsync("contoso/orders", "$p1$.Where($p2$).FirstOrDefault()\n=>\n$p1$.FirstOrDefault($p2$)", Cancel)).ShouldBeTrue();
        (await store.WasProposedAsync("contoso/billing", "$p1$.Where($p2$).FirstOrDefault()\n=>\n$p1$.FirstOrDefault($p2$)", Cancel)).ShouldBeFalse();
    }

    protected abstract ISuggestionStore CreateStore();

    private static StoredSuggestion Suggestion(long commentId, string repository, int hour = 9) => new(
        repository,
        commentId,
        41,
        "src/A.cs",
        "5e8a0c2f4b6d8e1a3c5e7f9b1d3f5a7c9e1b3d5f",
        10,
        10,
        "x.FirstOrDefault(p)",
        "x.Where(p).FirstOrDefault()",
        "x.FirstOrDefault(p)",
        "alice",
        new Uri($"https://github.com/{repository}/pull/41#discussion_r{commentId}"),
        new DateTimeOffset(2026, 12, 1, hour, 0, 0, TimeSpan.Zero));
}
