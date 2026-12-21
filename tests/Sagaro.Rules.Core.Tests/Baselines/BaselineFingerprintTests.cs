using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Baselines;
using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Core.Tests.Baselines;

public sealed class BaselineFingerprintTests
{
    private static readonly CompiledRuleSet Now = CompiledRuleSet.Create([A.Rule().ToRuleFile()]);

    private static async Task<IReadOnlyList<FingerprintedFinding>> FingerprintAsync(string code)
    {
        Document document = new TestHost().WithSource("Code.cs", code).Project.Documents.Single();
        SemanticModel model = (await document.GetSemanticModelAsync(TestContext.Current.CancellationToken))!;
        ImmutableArray<RuleFinding> findings = RuleEvaluator.Analyze(Now, model.SyntaxTree, model, "Test", null, TestContext.Current.CancellationToken);
        return BaselineFingerprint.ForFile(findings, "src/Test/Code.cs");
    }

    [Fact]
    public async Task Given_a_violation_When_fingerprinted_Then_the_inputs_are_rule_file_member_code_and_occurrence()
    {
        IReadOnlyList<FingerprintedFinding> result = await FingerprintAsync("class C { System.DateTime M() => System.DateTime.Now; }");

        BaselineEntry entry = result.ShouldHaveSingleItem().Entry;
        // A literal on purpose: a different hash orphans every baseline file users have committed.
        entry.Fingerprint.ShouldBe("1ce84bceb803f187e49b9c198f8b4a6e");
        entry.Snippet.ShouldBe("System.DateTime.Now");
        entry.File.ShouldBe("src/Test/Code.cs");
    }

    [Fact]
    public async Task Given_the_same_code_on_other_lines_When_fingerprinted_Then_the_fingerprint_is_the_same()
    {
        IReadOnlyList<FingerprintedFinding> before = await FingerprintAsync("class C { System.DateTime M() => System.DateTime.Now; }");

        IReadOnlyList<FingerprintedFinding> after = await FingerprintAsync("// moved\n\nclass C\n{\n    int x;\n\n    System.DateTime M() =>\n        System.DateTime  .Now;\n}");

        after.Single().Entry.Fingerprint.ShouldBe(before.Single().Entry.Fingerprint);
    }

    [Fact]
    public async Task Given_two_identical_violations_in_one_member_When_fingerprinted_Then_they_differ()
    {
        IReadOnlyList<FingerprintedFinding> result = await FingerprintAsync("class C { bool M() => System.DateTime.Now == System.DateTime.Now; }");

        result.Select(r => r.Entry.Fingerprint).Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public async Task Given_violations_in_nested_types_When_fingerprinted_Then_the_member_names_the_types()
    {
        Document document = new TestHost().WithSource("Code.cs", "class Outer { class Inner { System.DateTime P => System.DateTime.Now; } }").Project.Documents.Single();
        SyntaxNode now = (await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken))!.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax>().Last();

        BaselineFingerprint.EnclosingMember(now).ShouldBe("Outer.Inner.P");
    }
}
