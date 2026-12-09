using Sagaro.Rules.Core.Baselines;

namespace Sagaro.Rules.Core.Tests.Baselines;

public sealed class BaselineUpdateTests
{
    private static BaselineEntry Entry(string fingerprint) => new("src/A.cs", fingerprint, "DateTime.Now");

    [Fact]
    public void Given_fixed_and_new_violations_When_compared_Then_the_baseline_only_shrinks()
    {
        Baseline previous = new("SR0001", [Entry("a"), Entry("b"), Entry("c")]);

        BaselineUpdate update = BaselineUpdate.Compare(previous, [Entry("a"), Entry("d")]);

        update.Shrunk.Entries.Select(e => e.Fingerprint).ShouldBe(["a"]);
        update.Fixed.Count.ShouldBe(2);
        update.New.ShouldHaveSingleItem().Fingerprint.ShouldBe("d");
    }

    [Fact]
    public void Given_fixed_and_new_violations_When_summarized_Then_it_reads_as_a_burn_down()
    {
        Baseline previous = new("SR0001", [Entry("a"), Entry("b"), Entry("c")]);

        BaselineUpdate update = BaselineUpdate.Compare(previous, [Entry("a"), Entry("d"), Entry("e")]);

        update.Summary.ShouldBe("SR0001: 3 baselined → 1 (2 fixed). 2 new violations are NOT baselined.");
    }

    [Fact]
    public void Given_nothing_changed_When_summarized_Then_no_new_violations_are_mentioned()
    {
        Baseline previous = new("SR0001", [Entry("a")]);

        BaselineUpdate.Compare(previous, [Entry("a")]).Summary.ShouldBe("SR0001: 1 baselined → 1 (0 fixed).");
    }
}
