using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// A suggestion block on a file → a replace rule: the minimal before/after pair (<see cref="SuggestionPairExtractor"/>),
/// then <see cref="RuleInference"/> bound at the commented line when that line is in a method body.
/// </summary>
public static class SuggestionInference
{
    /// <param name="path">The file's path in the repo.</param>
    /// <param name="fileText">The file at the commit the comment's lines refer to.</param>
    /// <param name="startLine">First commented line (1-based).</param>
    /// <param name="endLine">Last commented line.</param>
    /// <param name="suggestion">The suggestion block's body.</param>
    /// <param name="cancellationToken">Cancels compilation.</param>
    public static async Task<InferredRuleResult> InferAsync(string path, string fileText, int startLine, int endLine, string suggestion, CancellationToken cancellationToken)
    {
        SuggestionPairResult pair = SuggestionPairExtractor.FromFile(fileText, startLine, endLine, suggestion);
        if (pair.Status != SuggestionPairStatus.Success)
        {
            return new InferredRuleResult(null, pair.Error);
        }

        SemanticSource source = await SemanticSource.CompileAsync(path, fileText, cancellationToken);
        InferenceContext? context = source.ContextAt(startLine);
        InferenceResult inferred = RuleInference.Infer(pair.Before, pair.After, context);
        if (!inferred.IsSuccess && context is not null)
        {
            context = null;
            inferred = RuleInference.Infer(pair.Before, pair.After);
        }

        return inferred.IsSuccess
            ? new InferredRuleResult(new InferredRule(inferred.Draft!, pair.Before, pair.After, inferred.Notes, context is not null), null)
            : new InferredRuleResult(null, inferred.Error);
    }
}
