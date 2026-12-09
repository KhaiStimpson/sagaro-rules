using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

public sealed class SuggestionMinerTests
{
    [Fact]
    public void Given_equivalent_suggestions_with_different_names_When_mined_Then_they_form_one_cluster()
    {
        ReviewSuggestion[] suggestions =
        [
            new("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", "alice", 12, "src/Customer.cs"),
            new("string.IsNullOrWhiteSpace(order.Title)", "order.Title.IsBlank()", "bob", 15, "src/Order.cs"),
        ];

        SuggestionMiningResult result = SuggestionMiner.Mine(suggestions);

        SuggestionCluster cluster = result.Clusters.ShouldHaveSingleItem();
        cluster.Count.ShouldBe(2);
        cluster.Summary.ShouldBe("Suggested 2 times by 2 reviewers");
    }

    [Fact]
    public void Given_a_cluster_When_mined_Then_it_carries_a_ready_rule_draft()
    {
        ReviewSuggestion[] suggestions = [new("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", "alice", 12, "src/Customer.cs")];

        SuggestionCluster cluster = SuggestionMiner.Mine(suggestions).Clusters.ShouldHaveSingleItem();

        (cluster.Draft.Match, cluster.Draft.Replace).ShouldBe(("string.IsNullOrWhiteSpace($name$)", "$name$.IsBlank()"));
    }

    [Fact]
    public void Given_whole_lines_as_before_and_after_When_mined_Then_they_cluster_with_the_minimal_expression()
    {
        ReviewSuggestion[] suggestions =
        [
            new("        if (string.IsNullOrWhiteSpace(customer.Name)) return false;", "        if (customer.Name.IsBlank()) return false;", "alice", 12, "a.cs"),
            new("string.IsNullOrWhiteSpace(order.Title)", "order.Title.IsBlank()", "bob", 15, "b.cs"),
        ];

        SuggestionMiningResult result = SuggestionMiner.Mine(suggestions);

        result.Clusters.ShouldHaveSingleItem().Count.ShouldBe(2);
    }

    [Fact]
    public void Given_the_same_reviewer_twice_When_mined_Then_the_summary_counts_one_reviewer()
    {
        ReviewSuggestion[] suggestions =
        [
            new("x.Count() > 0", "x.Any()", "alice", 1, "a.cs"),
            new("orders.Count() > 0", "orders.Any()", "Alice", 2, "b.cs"),
        ];

        SuggestionCluster cluster = SuggestionMiner.Mine(suggestions).Clusters.ShouldHaveSingleItem();

        cluster.Summary.ShouldBe("Suggested 2 times by 1 reviewer");
    }

    [Fact]
    public void Given_different_rules_When_mined_Then_clusters_are_sorted_by_count()
    {
        ReviewSuggestion[] suggestions =
        [
            new("DateTime.Now", "clock.Now", "carol", 3, "c.cs"),
            new("x.Count() > 0", "x.Any()", "alice", 1, "a.cs"),
            new("items.Count() > 0", "items.Any()", "bob", 2, "b.cs"),
        ];

        SuggestionMiningResult result = SuggestionMiner.Mine(suggestions);

        result.Clusters.Select(c => c.Count).ShouldBe([2, 1]);
        result.Clusters[0].Reviewers.ShouldBe(["alice", "bob"]);
    }

    [Fact]
    public void Given_suggestions_that_cannot_become_rules_When_mined_Then_they_are_rejected_with_a_reason()
    {
        ReviewSuggestion[] suggestions =
        [
            new("Foo(a)", "Foo(a)", "alice", 1, "a.cs"),
            new("Foo(a,", "Bar(a)", "bob", 2, "b.cs"),
        ];

        SuggestionMiningResult result = SuggestionMiner.Mine(suggestions);

        result.Clusters.ShouldBeEmpty();
        result.Rejected.Count.ShouldBe(2);
        result.Rejected.ShouldAllBe(r => r.Reason.Length > 0);
    }
}
