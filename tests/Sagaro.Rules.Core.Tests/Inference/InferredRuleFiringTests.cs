using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

/// <summary>Inferred drafts with binary and statement roots run in the engine and fire on the code they came from.</summary>
public sealed class InferredRuleFiringTests
{
    [Fact]
    public void Given_a_count_comparison_rewritten_to_any_When_inferred_Then_the_draft_fires_on_the_before_code()
    {
        ContextCode code = ContextCode.Create("bool any = items.Count() > 0;");
        RuleDraft draft = RuleInference.Infer("items.Count() > 0", "items.Any()").Draft.ShouldNotBeNull();

        RuleFinding finding = draft.FindingsIn(code.Tree, code.Model).ShouldHaveSingleItem();

        finding.Replacement.ShouldBe("items.Any()");
    }

    [Fact]
    public void Given_a_count_comparison_rewritten_to_any_When_inferred_Then_the_draft_compiles()
    {
        RuleDraft draft = RuleInference.Infer("items.Count() > 0", "items.Any()").Draft.ShouldNotBeNull();

        draft.ShouldCompile();
    }

    [Fact]
    public void Given_a_null_check_statement_rewritten_to_throw_if_null_When_inferred_Then_the_draft_fires_on_the_before_code()
    {
        const string Before = "if (x == null) throw new ArgumentNullException(nameof(x));";
        ContextCode code = ContextCode.Create(Before);
        RuleDraft draft = RuleInference.Infer(Before, "ArgumentNullException.ThrowIfNull(x);").Draft.ShouldNotBeNull();

        RuleFinding finding = draft.FindingsIn(code.Tree, code.Model).ShouldHaveSingleItem();

        finding.Replacement.ShouldBe("ArgumentNullException.ThrowIfNull(x);");
    }

    [Fact]
    public void Given_a_null_check_statement_inferred_with_context_When_run_Then_the_qualified_draft_fires()
    {
        const string Before = "if (x == null) throw new ArgumentNullException(nameof(x));";
        ContextCode code = ContextCode.Create(Before);
        RuleDraft draft = RuleInference.Infer(Before, "ArgumentNullException.ThrowIfNull(x);", code.Context).Draft.ShouldNotBeNull();

        draft.FindingsIn(code.Tree, code.Model).ShouldHaveSingleItem().Node.ShouldBeAssignableTo<IfStatementSyntax>();
    }
}
