namespace Sagaro.Rules.Core.Inference;

/// <summary>
/// Before → after inference (design 8.2), deterministic and without an LLM: parse both snippets, find the
/// maximal code they share (anti-unification), and turn it into placeholders.
/// <c>string.IsNullOrWhiteSpace(customer.Name)</c> + <c>customer.Name.IsBlank()</c> gives
/// <c>string.IsNullOrWhiteSpace($value$)</c> → <c>$value$.IsBlank()</c>.
/// </summary>
public static class RuleInference
{
    /// <param name="before">An expression, a statement or several statements.</param>
    /// <param name="after">The same kind of code as <paramref name="before"/>.</param>
    /// <param name="context">Optional: where the code lives, for parameter names, type constraints, qualified types and usings.</param>
    public static InferenceResult Infer(string before, string after, InferenceContext? context = null)
    {
        if (Snippet.Parse(before, out string beforeError) is not { } beforeSnippet)
        {
            return InferenceResult.Invalid($"The before code is not valid C#: {beforeError}");
        }

        if (Snippet.Parse(after, out string afterError) is not { } afterSnippet)
        {
            return InferenceResult.Invalid($"The after code is not valid C#: {afterError}");
        }

        if ((beforeSnippet.Kind == SnippetKind.Expression) != (afterSnippet.Kind == SnippetKind.Expression))
        {
            return InferenceResult.Invalid("The before and after code must both be expressions or both be statements.");
        }

        if (beforeSnippet.IsEquivalentTo(afterSnippet))
        {
            return InferenceResult.NoChange(beforeSnippet.Kind);
        }

        beforeSnippet.Bind(context);
        afterSnippet.Bind(context);
        return new Inferrer(beforeSnippet, afterSnippet).Run(context is not null);
    }
}
