using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class SuggestionFingerprintTests
{
    // A literal on purpose: a different id brings back every suggestion users have dismissed.
    [Fact]
    public void Given_a_kind_and_facts_When_fingerprinted_Then_the_id_is_the_published_one() =>
        SuggestionFingerprint.Create(SuggestionKind.Inconsistency, "a", "b").ShouldBe("inconsistency-16568e74d1bb3de8");
}
