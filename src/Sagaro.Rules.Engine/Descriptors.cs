using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Engine;

/// <summary>
/// The Roslyn side of the id pool in <see cref="RuleIds"/>: one descriptor per pool id, declared up
/// front because Roslyn needs every diagnostic id before rule files are read.
/// </summary>
internal static class Descriptors
{
    public const string Category = "SagaroRules";

    public static readonly DiagnosticDescriptor Suggestion = new(
        RuleIds.SuggestionId,
        "Sagaro rule suggestion",
        "{0}",
        Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        helpLinkUri: RuleIds.DefaultHelpUrl(RuleIds.SuggestionId),
        description: "Sagaro Rules found a rule your codebase already implies. Use the lightbulb to create it.");

    public static readonly DiagnosticDescriptor ConfigError = new(
        RuleIds.InvalidRuleId,
        "Invalid Sagaro rule",
        "{0}: {1}",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        helpLinkUri: RuleIds.DefaultHelpUrl(RuleIds.InvalidRuleId),
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static readonly ImmutableArray<DiagnosticDescriptor> Pool = CreatePool();

    private static readonly Dictionary<string, DiagnosticDescriptor> PoolById = Pool.ToDictionary(d => d.Id, StringComparer.Ordinal);

    public static bool TryGetPoolDescriptor(string id, out DiagnosticDescriptor descriptor) =>
        PoolById.TryGetValue(RuleIds.Normalize(id), out descriptor!);

    private static ImmutableArray<DiagnosticDescriptor> CreatePool()
    {
        ImmutableArray<DiagnosticDescriptor>.Builder builder = ImmutableArray.CreateBuilder<DiagnosticDescriptor>(RuleIds.PackPoolLast - RuleIds.PoolFirst + 1);
        for (int i = RuleIds.PoolFirst; i <= RuleIds.PackPoolLast; i++)
        {
            string id = RuleIds.Format(i);
            builder.Add(new DiagnosticDescriptor(id, "Sagaro rule " + id, "{0}", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true));
        }

        return builder.MoveToImmutable();
    }
}
