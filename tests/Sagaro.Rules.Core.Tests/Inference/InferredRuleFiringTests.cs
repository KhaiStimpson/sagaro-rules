using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

/// <summary>Inferred drafts run in the engine, fire on the code they came from and fix it to the after code.</summary>
public sealed class InferredRuleFiringTests
{
    [Theory]
    [InlineData("items.Count() > 0", "items.Any()", "bool any = items.Count() > 0;", false)]
    [InlineData("if (x == null) throw new ArgumentNullException(nameof(x));", "ArgumentNullException.ThrowIfNull(x);", "if (x == null) throw new ArgumentNullException(nameof(x));", false)]
    [InlineData("if (x == null) throw new ArgumentNullException(nameof(x));", "ArgumentNullException.ThrowIfNull(x);", "if (x == null) throw new ArgumentNullException(nameof(x));", true)]
    [InlineData("string.IsNullOrWhiteSpace(customer.Name)", "customer.Name.IsBlank()", "bool blank = string.IsNullOrWhiteSpace(customer.Name);", true)]
    [InlineData("DateTime.Now", "clock.Now", "System.DateTime now = DateTime.Now;", true)]
    public void Given_an_inferred_draft_When_run_on_the_before_code_Then_it_fires_once_and_its_fix_is_the_after_code(string before, string after, string body, bool withContext)
    {
        ContextCode code = ContextCode.Create(body);
        RuleDraft draft = RuleInference.Infer(before, after, withContext ? code.Context : null).Draft.ShouldNotBeNull();

        RuleFinding finding = draft.FindingsIn(code.Tree, code.Model).ShouldHaveSingleItem();

        finding.Node.ToString().ShouldBe(before);
        finding.Replacement.ShouldBe(after);
    }
}
