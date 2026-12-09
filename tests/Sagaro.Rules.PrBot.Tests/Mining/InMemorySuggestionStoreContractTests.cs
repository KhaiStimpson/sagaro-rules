using Sagaro.Rules.PrBot.Mining;

namespace Sagaro.Rules.PrBot.Tests.Mining;

public sealed class InMemorySuggestionStoreContractTests : SuggestionStoreContract
{
    protected override ISuggestionStore CreateStore() => new InMemorySuggestionStore();
}
