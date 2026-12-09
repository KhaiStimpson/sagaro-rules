using Sagaro.Rules.PrBot.Mining;

namespace Sagaro.Rules.PrBot.Tests.Mining;

public sealed class JsonFileSuggestionStoreContractTests : SuggestionStoreContract, IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "sagaro-prbot-tests", Guid.NewGuid().ToString("N"));
    private readonly List<JsonFileSuggestionStore> _stores = [];

    [Fact]
    public async Task Given_suggestions_written_by_one_store_When_a_new_store_opens_the_same_file_Then_it_sees_them()
    {
        string path = Path.Combine(_folder, "suggestions.json");
        using (JsonFileSuggestionStore first = new(path))
        {
            await first.AddAsync([new StoredSuggestion("contoso/orders", 1, 41, "a.cs", "sha", 1, 1, "s", "b", "a", "alice", new Uri("https://github.com/x"), DateTimeOffset.UnixEpoch)], TestContext.Current.CancellationToken);
        }

        using JsonFileSuggestionStore second = new(path);

        (await second.ListAsync("contoso/orders", TestContext.Current.CancellationToken)).ShouldHaveSingleItem().Reviewer.ShouldBe("alice");
    }

    public void Dispose()
    {
        foreach (JsonFileSuggestionStore store in _stores)
        {
            store.Dispose();
        }

        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    protected override ISuggestionStore CreateStore()
    {
        JsonFileSuggestionStore store = new(Path.Combine(_folder, "suggestions.json"));
        _stores.Add(store);
        return store;
    }
}
