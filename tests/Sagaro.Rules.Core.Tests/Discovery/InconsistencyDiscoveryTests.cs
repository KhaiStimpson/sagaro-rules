using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Core.Tests.Discovery;

public sealed class InconsistencyDiscoveryTests
{
    private static TestSolution OneProject(string code) => new TestSolution().WithProject("App", p => p.WithSource("Code.cs", code));

    private static string Repeat(string statement, int times) => string.Concat(Enumerable.Repeat(statement + "\n", times));

    private static string Method(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        public class C
        {
            public void M(List<int> items, IEnumerable<string> names)
            {
                string s;
                bool b;
                DateTime t;
                DateTimeOffset o;
        {{body}}
            }
        }
        """;

    [Fact]
    public async Task Given_mostly_string_Empty_When_discovery_runs_Then_it_suggests_replacing_the_empty_literal()
    {
        TestSolution solution = OneProject(Method(Repeat("s = string.Empty;", 6) + "s = \"\";"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        Suggestion suggestion = suggestions.ShouldHaveSingleItem();
        suggestion.Kind.ShouldBe(SuggestionKind.Inconsistency);
        suggestion.Title.ShouldBe("Use string.Empty instead of \"\"");
        suggestion.Evidence.Summary.ShouldBe("86% of 7 uses are string.Empty");
        suggestion.Evidence.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Given_mostly_string_Empty_When_discovery_runs_Then_the_draft_replaces_the_minority_form()
    {
        TestSolution solution = OneProject(Method(Repeat("s = string.Empty;", 6) + "s = \"\";"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        RuleDraft draft = suggestions.ShouldHaveSingleItem().Draft.ShouldNotBeNull();
        draft.Match.ShouldBe("\"\"");
        draft.Replace.ShouldBe("string.Empty");
    }

    [Fact]
    public async Task Given_mostly_empty_literals_When_discovery_runs_Then_it_suggests_replacing_string_Empty()
    {
        TestSolution solution = OneProject(Method(Repeat("s = \"\";", 5) + "s = String.Empty;"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        RuleDraft draft = suggestions.ShouldHaveSingleItem().Draft.ShouldNotBeNull();
        draft.Match.ShouldBe("string.Empty");
        draft.Replace.ShouldBe("\"\"");
    }

    [Fact]
    public async Task Given_empty_literals_where_string_Empty_is_not_allowed_When_discovery_runs_Then_they_are_not_counted()
    {
        TestSolution solution = OneProject($$"""
            using System;
            public class C
            {
                public const string None = "";

                [Obsolete("")]
                public string M(string a = "")
                {
                    const string local = "";
                    switch (a)
                    {
                        case "":
                            return local;
                    }

                    {{Repeat("a = string.Empty;", 5)}}
                    return a is "" ? a : a switch { "" => a, _ => a };
                }
            }
            """);

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_even_split_When_discovery_runs_Then_there_is_no_suggestion()
    {
        TestSolution solution = OneProject(Method(Repeat("s = string.Empty;", 4) + Repeat("s = \"\";", 4)));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_fewer_than_five_uses_When_discovery_runs_Then_there_is_no_suggestion()
    {
        TestSolution solution = OneProject(Method(Repeat("s = string.Empty;", 3) + "s = \"\";"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_stricter_majority_threshold_When_the_majority_is_below_it_Then_there_is_no_suggestion()
    {
        TestSolution solution = OneProject(Method(Repeat("s = string.Empty;", 6) + "s = \"\";"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync(new DiscoveryOptions { InconsistencyMajority = 0.9 });

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_mostly_Any_When_code_compares_Count_to_zero_Then_it_suggests_Any()
    {
        TestSolution solution = OneProject(Method(Repeat("b = items.Any();", 5) + "b = items.Count() > 0;"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        Suggestion suggestion = suggestions.ShouldHaveSingleItem();
        suggestion.Title.ShouldBe("Use .Any() instead of .Count() > 0");
        suggestion.Draft.ShouldNotBeNull().Match.ShouldBe("$source$.Count() > 0");
        suggestion.Draft.Replace.ShouldBe("$source$.Any()");
    }

    [Fact]
    public async Task Given_mostly_Any_When_code_counts_with_a_predicate_Then_it_suggests_Any_with_the_predicate()
    {
        TestSolution solution = OneProject(Method(Repeat("b = names.Any();", 5) + "b = names.Count(n => n.Length > 1) != 0;"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        RuleDraft draft = suggestions.ShouldHaveSingleItem().Draft.ShouldNotBeNull();
        draft.Match.ShouldBe("$source$.Count($predicate$) != 0");
        draft.Replace.ShouldBe("$source$.Any($predicate$)");
    }

    [Fact]
    public async Task Given_a_Count_method_that_is_not_Enumerable_Count_When_discovery_runs_Then_it_is_not_counted()
    {
        TestSolution solution = OneProject(Method(Repeat("b = items.Any();", 5) + "b = new Bag().Count() > 0;") + "public class Bag { public int Count() => 0; }");

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_mostly_Count_comparisons_When_discovery_runs_Then_it_never_suggests_Count_over_Any()
    {
        TestSolution solution = OneProject(Method(Repeat("b = items.Count() > 0;", 5) + "b = items.Any();"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_mostly_DateTime_UtcNow_When_code_uses_DateTime_Now_Then_it_suggests_UtcNow()
    {
        TestSolution solution = OneProject(Method(Repeat("t = DateTime.UtcNow;", 5) + "t = DateTime.Now;"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        Suggestion suggestion = suggestions.ShouldHaveSingleItem();
        suggestion.Title.ShouldBe("Use DateTime.UtcNow instead of DateTime.Now");
        suggestion.Draft.ShouldNotBeNull().Match.ShouldBe("System.DateTime.Now");
        suggestion.Draft.Replace.ShouldBe("System.DateTime.UtcNow");
    }

    [Fact]
    public async Task Given_mostly_DateTimeOffset_UtcNow_When_code_uses_DateTimeOffset_Now_Then_it_suggests_UtcNow()
    {
        TestSolution solution = OneProject(Method(Repeat("o = DateTimeOffset.UtcNow;", 5) + "o = DateTimeOffset.Now;"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldHaveSingleItem().Draft.ShouldNotBeNull().Match.ShouldBe("System.DateTimeOffset.Now");
    }

    [Fact]
    public async Task Given_an_existing_rule_for_the_minority_form_When_discovery_runs_Then_there_is_no_suggestion()
    {
        TestSolution solution = OneProject(Method(Repeat("t = DateTime.UtcNow;", 5) + "t = DateTime.Now;"))
            .WithRule(A.Rule().WithId("SR0002").Matching("System.DateTime.Now"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_empty_literal_suggestion_When_its_draft_runs_Then_it_fires_on_the_literal_only()
    {
        TestSolution solution = OneProject(Method(Repeat("s = string.Empty;", 6) + "s = \"\";"));
        RuleDraft draft = (await solution.DiscoverAsync()).ShouldHaveSingleItem().Draft.ShouldNotBeNull();

        IReadOnlyList<Evaluation.RuleFinding> findings = await draft.FindingsInAsync(solution.Build());

        findings.ShouldHaveSingleItem().Replacement.ShouldBe("string.Empty");
    }

    [Fact]
    public async Task Given_a_count_comparison_suggestion_When_its_draft_runs_Then_it_fires_on_the_comparison()
    {
        TestSolution solution = OneProject(Method(Repeat("b = items.Any();", 5) + "b = items.Count() > 0;"));
        RuleDraft draft = (await solution.DiscoverAsync()).ShouldHaveSingleItem().Draft.ShouldNotBeNull();

        IReadOnlyList<Evaluation.RuleFinding> findings = await draft.FindingsInAsync(solution.Build());

        findings.ShouldHaveSingleItem().Replacement.ShouldBe("items.Any()");
    }

    [Fact]
    public async Task Given_a_count_with_predicate_suggestion_When_its_draft_runs_Then_it_fires_on_the_comparison()
    {
        TestSolution solution = OneProject(Method(Repeat("b = names.Any();", 5) + "b = names.Count(n => n.Length > 1) != 0;"));
        RuleDraft draft = (await solution.DiscoverAsync()).ShouldHaveSingleItem().Draft.ShouldNotBeNull();

        IReadOnlyList<Evaluation.RuleFinding> findings = await draft.FindingsInAsync(solution.Build());

        findings.ShouldHaveSingleItem().Replacement.ShouldBe("names.Any(n => n.Length > 1)");
    }
}
