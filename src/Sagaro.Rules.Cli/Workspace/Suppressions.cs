using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// The findings a build never shows: under <c>#pragma warning disable</c>, a <c>[SuppressMessage]</c> on the code or in a
/// global suppression file, or of a rule the project switches off (<c>NoWarn</c>, <c>.editorconfig</c> severity <c>none</c>).
/// The compiler applies these to the analyzer's diagnostics; the commands run the rules without it, so they ask Roslyn here.
/// </summary>
internal static class Suppressions
{
    private const string Index = "Index";

    /// <summary>The findings among <paramref name="findings"/> (all in <paramref name="compilation"/>) that are suppressed.</summary>
    public static ImmutableHashSet<RuleFinding> In(ImmutableArray<RuleFinding> findings, Compilation compilation)
    {
        if (findings.IsEmpty)
        {
            return [];
        }

        // Roslyn answers with new diagnostics and leaves out the ones that are switched off, so each carries its finding's index.
        IEnumerable<Diagnostic> diagnostics = findings.Select((finding, i) => Diagnostic.Create(
            new DiagnosticDescriptor(finding.Rule.Id, finding.Rule.Id, finding.Rule.Id, "SagaroRules", finding.Rule.DiagnosticSeverity ?? DiagnosticSeverity.Warning, isEnabledByDefault: true),
            finding.Location,
            ImmutableDictionary<string, string?>.Empty.Add(Index, i.ToString(CultureInfo.InvariantCulture))));
        HashSet<int> reported = [.. CompilationWithAnalyzers.GetEffectiveDiagnostics(diagnostics, compilation)
            .Where(d => !d.IsSuppressed)
            .Select(d => int.Parse(d.Properties[Index]!, CultureInfo.InvariantCulture))];
        return reported.Count == findings.Length ? [] : [.. findings.Where((_, i) => !reported.Contains(i))];
    }
}
