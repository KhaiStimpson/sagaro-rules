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

    [Theory]
    [InlineData("s = string.Empty;", 6, "s = \"\";", "Use string.Empty instead of \"\"", "\"\"", "string.Empty", "string.Empty")]
    [InlineData("s = \"\";", 5, "s = String.Empty;", "Use \"\" instead of string.Empty", "string.Empty", "\"\"", "\"\"")]
    [InlineData("b = items.Any();", 5, "b = items.Count() > 0;", "Use .Any() instead of .Count() > 0", "$source$.Count() > 0", "$source$.Any()", "items.Any()")]
    [InlineData("b = names.Any();", 5, "b = names.Count(n => n.Length > 1) != 0;", "Use .Any() instead of .Count(predicate) != 0", "$source$.Count($predicate$) != 0", "$source$.Any($predicate$)", "names.Any(n => n.Length > 1)")]
    [InlineData("t = DateTime.UtcNow;", 5, "t = DateTime.Now;", "Use DateTime.UtcNow instead of DateTime.Now", "System.DateTime.Now", "System.DateTime.UtcNow", "System.DateTime.UtcNow")]
    [InlineData("o = DateTimeOffset.UtcNow;", 5, "o = DateTimeOffset.Now;", "Use DateTimeOffset.UtcNow instead of DateTimeOffset.Now", "System.DateTimeOffset.Now", "System.DateTimeOffset.UtcNow", "System.DateTimeOffset.UtcNow")]
    public async Task Given_one_use_of_a_minority_form_When_discovery_runs_Then_the_draft_fires_on_it_only_and_replaces_it(
        string majority, int times, string minority, string title, string match, string replace, string replacement)
    {
        TestSolution solution = OneProject(Method(Repeat(majority, times) + minority));

        Suggestion suggestion = (await solution.DiscoverAsync()).ShouldHaveSingleItem();
        RuleDraft draft = suggestion.Draft.ShouldNotBeNull();
        IReadOnlyList<Evaluation.RuleFinding> findings = await draft.FindingsInAsync(solution.Build());

        (suggestion.Title, draft.Match, draft.Replace).ShouldBe((title, match, replace));
        findings.ShouldHaveSingleItem().Replacement.ShouldBe(replacement);
    }

    [Fact]
    public async Task Given_mostly_string_Empty_When_discovery_runs_Then_the_evidence_counts_both_forms()
    {
        TestSolution solution = OneProject(Method(Repeat("s = string.Empty;", 6) + "s = \"\";"));

        Suggestion suggestion = (await solution.DiscoverAsync()).ShouldHaveSingleItem();

        suggestion.Kind.ShouldBe(SuggestionKind.Inconsistency);
        suggestion.Evidence.Summary.ShouldBe("86% of 7 uses are string.Empty");
        suggestion.Evidence.Count.ShouldBe(1);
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

    public static TheoryData<string> NothingToSuggest() => new()
    {
        new TheoryDataRow<string>(Method(Repeat("s = string.Empty;", 4) + Repeat("s = \"\";", 4))) { Label = "an even split" },
        new TheoryDataRow<string>(Method(Repeat("s = string.Empty;", 3) + "s = \"\";")) { Label = "fewer than five uses" },
        new TheoryDataRow<string>(Method(Repeat("b = items.Count() > 0;", 5) + "b = items.Any();")) { Label = "mostly Count() > 0, which is never better than Any()" },
        new TheoryDataRow<string>(Method(Repeat("b = items.Any();", 5) + "b = new Bag().Count() > 0;") + "public class Bag { public int Count() => 0; }") { Label = "a Count() that isn't Enumerable.Count" },
    };

    [Theory]
    [MemberData(nameof(NothingToSuggest))]
    public async Task Given_no_clear_better_form_When_discovery_runs_Then_there_is_no_suggestion(string code)
    {
        IReadOnlyList<Suggestion> suggestions = await OneProject(code).DiscoverAsync();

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
    public async Task Given_an_existing_rule_for_the_minority_form_When_discovery_runs_Then_there_is_no_suggestion()
    {
        TestSolution solution = OneProject(Method(Repeat("t = DateTime.UtcNow;", 5) + "t = DateTime.Now;"))
            .WithRule(A.Rule().WithId("SR0002").Matching("System.DateTime.Now"));

        IReadOnlyList<Suggestion> suggestions = await solution.DiscoverAsync();

        suggestions.ShouldBeEmpty();
    }
}
