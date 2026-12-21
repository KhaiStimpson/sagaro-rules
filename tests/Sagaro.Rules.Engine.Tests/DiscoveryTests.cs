using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Engine.Discovery;

namespace Sagaro.Rules.Engine.Tests;

public sealed class DiscoveryTests
{
    private const string DismissedPath = TestPaths.RepoRoot + @".sagaro\dismissed.yaml";

    private const string DirectCall = "public class C { public bool M(string a) => string.IsNullOrWhiteSpace(a); }";

    private static TestHost PrototypeHost() => new TestHost()
        .WithSource("Ext.cs", Snippets.IsBlankExtension)
        .WithSource("Code.cs", DirectCall);

    /// <summary>What the CLI's runner suggests for the same code as <see cref="PrototypeHost"/>.</summary>
    private static Task<IReadOnlyList<Suggestion>> PrototypeSuggestionsAsync() => new TestSolution()
        .WithProject("Test", p => p.WithSource("Ext.cs", Snippets.IsBlankExtension).WithSource("Code.cs", DirectCall))
        .DiscoverAsync();

    private static async Task<IReadOnlyList<CodeAction>> FixesForAsync(TestHost host, Diagnostic diagnostic, CodeFixProvider provider)
    {
        Document document = host.Project.Documents.Single(d => d.FilePath == diagnostic.Location.SourceTree!.FilePath);
        List<CodeAction> actions = [];
        await provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (a, _) => actions.Add(a), TestContext.Current.CancellationToken));
        return actions;
    }

    public static TheoryData<string, string, string, string> Messages => new()
    {
        {
            "no NotNullWhen, one direct call", Snippets.IsBlankExtension, DirectCall,
            "Sagaro Rules: IsBlank() wraps string.IsNullOrWhiteSpace(), but 1 call site still calls it directly. Create a rule? "
            + "First copy [NotNullWhen(false)] to IsBlank's value parameter, or the rewritten calls will get nullable warnings (CS8604)."
        },
        {
            "no NotNullWhen, no direct calls", Snippets.IsBlankExtension, "public class C { }",
            "Sagaro Rules: IsBlank's value parameter is missing [NotNullWhen(false)], which string.IsNullOrWhiteSpace has. "
            + "Call sites rewritten to IsBlank() would get nullable warnings (CS8604). Copy the attribute?"
        },
        {
            "the sample's IsBlank with NotNullWhen", RepoFiles.Read("samples/Contoso.Orders/Extensions/StringExtensions.cs"), DirectCall,
            "Sagaro Rules: IsBlank() wraps string.IsNullOrWhiteSpace(), but 1 call site still calls it directly. Create a rule?"
        },
    };

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task Given_a_wrapper_When_SR9000_reports_Then_it_mentions_only_what_is_missing(string scenario, string wrapper, string code, string message)
    {
        TestHost host = new TestHost().WithSource("Ext.cs", wrapper).WithSource("Code.cs", code);

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new DiscoveryAnalyzer())).ShouldHaveSingleItem();

        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe(message, scenario);
    }

    [Fact]
    public async Task Given_a_wrapper_that_call_sites_bypass_When_discovery_runs_Then_it_suggests_a_rule_with_the_call_count_and_pattern()
    {
        TestHost host = new TestHost()
            .WithSource("Ext.cs", Snippets.IsBlankExtension)
            .WithSource("Code.cs", "public class C { public bool M(string a) => string.IsNullOrWhiteSpace(a) && string.IsNullOrWhiteSpace(a + a); }");

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new DiscoveryAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Id.ShouldBe("SR9000");
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldContain("2 call sites");
        diagnostic.Properties[DiscoveryAnalyzer.PropMatch].ShouldBe("string.IsNullOrWhiteSpace($value:string$)");
        diagnostic.Properties[DiscoveryAnalyzer.PropReplace].ShouldBe("$value$.IsBlank()");
    }

    [Fact]
    public async Task Given_an_SR9000_with_a_missing_attribute_When_the_nullability_fix_is_applied_Then_the_wrapper_gets_the_attribute_and_the_using()
    {
        TestHost host = PrototypeHost();
        Diagnostic diagnostic = (await host.DiagnosticsAsync(new DiscoveryAnalyzer())).ShouldHaveSingleItem();
        CodeAction action = (await FixesForAsync(host, diagnostic, new NullabilityAttributeCodeFixProvider())).ShouldHaveSingleItem();

        ImmutableArray<CodeActionOperation> operations = await action.GetOperationsAsync(TestContext.Current.CancellationToken);

        Solution changed = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution;
        string text = (await changed.GetProject(host.Project.Id)!.Documents.Single(d => d.Name == "Ext.cs").GetTextAsync(TestContext.Current.CancellationToken)).ToString();
        text.ShouldBe("""
            using System.Diagnostics.CodeAnalysis;

            namespace Contoso.Extensions;
            public static class StringExtensions
            {
                public static bool IsBlank([NotNullWhen(false)] this string? value) => string.IsNullOrWhiteSpace(value);
            }
            """, StringCompareShould.IgnoreLineEndings);
        action.Title.ShouldBe("Sagaro Rules: add [NotNullWhen(false)] to IsBlank's value parameter");
    }

    [Fact]
    public async Task Given_a_nullability_only_SR9000_When_asking_for_create_rule_fixes_Then_none_are_offered()
    {
        TestHost host = new TestHost().WithSource("Ext.cs", Snippets.IsBlankExtension);
        Diagnostic diagnostic = (await host.DiagnosticsAsync(new DiscoveryAnalyzer())).ShouldHaveSingleItem();

        IReadOnlyList<CodeAction> actions = await FixesForAsync(host, diagnostic, new SuggestionCodeFixProvider());

        actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_both_suggestions_in_dismissed_yaml_When_analyzed_Then_SR9000_is_not_reported()
    {
        IReadOnlyList<Suggestion> suggestions = await PrototypeSuggestionsAsync();
        TestHost host = PrototypeHost().WithRuleFile(DismissedPath, DismissalFile.Render(suggestions.Select(s => DismissedSuggestion.From(s))));

        ImmutableArray<Diagnostic> diagnostics = await host.DiagnosticsAsync(new DiscoveryAnalyzer());

        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_only_the_nullability_suggestion_dismissed_When_analyzed_Then_SR9000_no_longer_mentions_nullability()
    {
        IReadOnlyList<Suggestion> suggestions = await PrototypeSuggestionsAsync();
        Suggestion nullability = suggestions.Single(s => s.Kind == SuggestionKind.WrapperNullability);
        TestHost host = PrototypeHost().WithRuleFile(DismissedPath, DismissalFile.Render([DismissedSuggestion.From(nullability)]));

        Diagnostic diagnostic = (await host.DiagnosticsAsync(new DiscoveryAnalyzer())).ShouldHaveSingleItem();

        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldNotContain("NotNullWhen");
    }

    [Fact]
    public async Task Given_the_same_wrapper_When_the_analyzer_and_the_runner_see_it_Then_they_give_the_suggestion_the_same_id()
    {
        IReadOnlyList<Suggestion> suggestions = await PrototypeSuggestionsAsync();
        Diagnostic diagnostic = (await PrototypeHost().DiagnosticsAsync(new DiscoveryAnalyzer())).ShouldHaveSingleItem();

        diagnostic.Properties[DiscoveryAnalyzer.PropSuggestionId].ShouldBe(suggestions.Single(s => s.Kind == SuggestionKind.UnusedWrapper).Id);
    }
}
