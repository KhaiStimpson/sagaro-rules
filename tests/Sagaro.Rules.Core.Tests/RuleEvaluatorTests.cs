using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Evaluation;
using RuleSet = Sagaro.Rules.Core.Evaluation.RuleSet;

namespace Sagaro.Rules.Core.Tests;

public sealed class RuleEvaluatorTests
{
    private const string ThreeCalls = """
        namespace App;
        public class C
        {
            public bool A(string a) => string.IsNullOrWhiteSpace(a);
            public bool B(string? b) => System.String.IsNullOrWhiteSpace(b);
            public bool D(string? t) => string.IsNullOrWhiteSpace(t?.Trim() ?? "");
        }
        """;

    private static readonly RuleSet IsBlank = RuleSet.Create([A.Rule()
        .WithId("SR0001")
        .WithMessage("Use $value$.IsBlank()")
        .Matching("string.IsNullOrWhiteSpace($value:string$)")
        .ReplacingWith("$value$.IsBlank()")
        .WithUsing(Snippets.IsBlankNamespace)
        .ToRuleFile()]);

    private static async Task<(Document Document, ImmutableArray<RuleFinding> Findings)> AnalyzeAsync(string code, string documentName = "Code.cs")
    {
        TestHost host = new TestHost().WithSource("Ext.cs", Snippets.IsBlankExtension).WithSource("Code.cs", code);
        Document document = host.Project.Documents.Single(d => d.Name == documentName);
        SemanticModel model = (await document.GetSemanticModelAsync(TestContext.Current.CancellationToken))!;
        return (document, RuleEvaluator.Analyze(IsBlank, model.SyntaxTree, model, "Test", filePath: null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Given_a_tree_with_three_matches_When_analyzed_Then_each_finding_has_its_filled_message_and_replacement()
    {
        (_, ImmutableArray<RuleFinding> findings) = await AnalyzeAsync(ThreeCalls);

        findings.Select(f => f.Replacement).ShouldBe(["a.IsBlank()", "b.IsBlank()", "(t?.Trim() ?? \"\").IsBlank()"]);
        findings[0].DisplayMessage.ShouldBe("Use a.IsBlank() (SR0001, SR0001-rule.yaml)");
    }

    [Fact]
    public async Task Given_findings_When_the_fixer_applies_them_Then_every_match_is_rewritten_and_the_using_is_added_once()
    {
        (Document document, ImmutableArray<RuleFinding> findings) = await AnalyzeAsync(ThreeCalls);

        Document fixedDocument = await RuleFixer.ApplyAsync(document, findings, TestContext.Current.CancellationToken);

        string text = (await fixedDocument.GetTextAsync(TestContext.Current.CancellationToken)).ToString();
        text.ShouldNotContain("IsNullOrWhiteSpace");
        text.Split("using Contoso.Extensions;").Length.ShouldBe(2);
    }

    [Fact]
    public async Task Given_the_wrapper_itself_When_analyzed_Then_it_is_not_told_to_call_itself()
    {
        (_, ImmutableArray<RuleFinding> findings) = await AnalyzeAsync("public class C { }", "Ext.cs");

        findings.ShouldBeEmpty();
    }
}
