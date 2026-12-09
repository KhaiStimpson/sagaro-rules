using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Engine;

/// <summary>
/// Roslyn needs every diagnostic id declared before rule files are read, so the engine
/// declares a fixed pool (SR0001..SR0999) that rules claim ids from. Per-rule ids keep
/// .editorconfig overrides, #pragma and NoWarn working as developers expect.
/// </summary>
internal static class Descriptors
{
    public const string Category = "SagaroRules";
    public const int PoolSize = 999;
    public const string PoolFirstId = "SR0001";
    public const string PoolLastId = "SR0999";

    public const string SuggestionId = "SR9000";
    public const string ConfigErrorId = "SR9999";

    private static readonly Dictionary<string, DiagnosticDescriptor> PoolById = new();

    public static readonly DiagnosticDescriptor Suggestion = new(
        SuggestionId,
        "Sagaro rule suggestion",
        "{0}",
        Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Sagaro Rules found a rule your codebase already implies. Use the lightbulb to create it.");

    public static readonly DiagnosticDescriptor ConfigError = new(
        ConfigErrorId,
        "Invalid Sagaro rule",
        "{0}: {1}",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static readonly ImmutableArray<DiagnosticDescriptor> Pool;

    static Descriptors()
    {
        var builder = ImmutableArray.CreateBuilder<DiagnosticDescriptor>(PoolSize);
        for (var i = 1; i <= PoolSize; i++)
        {
            var id = "SR" + i.ToString("0000", CultureInfo.InvariantCulture);
            var d = new DiagnosticDescriptor(id, "Sagaro rule " + id, "{0}", Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);
            builder.Add(d);
            PoolById[id] = d;
        }
        Pool = builder.MoveToImmutable();
    }

    public static bool TryGetPoolDescriptor(string id, out DiagnosticDescriptor descriptor)
        => PoolById.TryGetValue(id.Trim().ToUpperInvariant(), out descriptor!);
}
