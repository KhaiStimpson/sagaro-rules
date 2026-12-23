using Sagaro.Rules.Core.Baselines;

namespace Sagaro.Rules.Core.Tests.Baselines;

public sealed class BaselineUpdateTests
{
    private static BaselineEntry Entry(string fingerprint) => new("src/A.cs", fingerprint, "DateTime.Now");

    private static BaselineEntry[] Entries(string fingerprints) => [.. fingerprints.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Entry)];

    [Fact]
    public void Given_fixed_and_new_violations_When_compared_Then_the_baseline_only_shrinks()
    {
        Baseline previous = new("SR0001", [Entry("a"), Entry("b"), Entry("c")]);

        BaselineUpdate update = BaselineUpdate.Compare(previous, [Entry("a"), Entry("d")], []);

        update.Shrunk.Entries.Select(e => e.Fingerprint).ShouldBe(["a"]);
        update.Fixed.Count.ShouldBe(2);
        update.New.ShouldHaveSingleItem().Fingerprint.ShouldBe("d");
    }

    [Theory]
    [InlineData("a b c", "a d e", "", "SR0001: 3 baselined → 1 (2 fixed). 2 new violations are NOT baselined.")]
    [InlineData("a", "a", "", "SR0001: 1 baselined → 1 (0 fixed).")]
    [InlineData("a b c", "a", "b d", "SR0001: 3 baselined → 1 (1 fixed, 1 suppressed).")]
    public void Given_a_baseline_and_the_current_violations_When_summarized_Then_it_reads_as_a_burn_down(string baselined, string current, string suppressed, string expected)
    {
        BaselineUpdate update = BaselineUpdate.Compare(new Baseline("SR0001", Entries(baselined)), Entries(current), Entries(suppressed));

        update.Summary.ShouldBe(expected);
    }
}
