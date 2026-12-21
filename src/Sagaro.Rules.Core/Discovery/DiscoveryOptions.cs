using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>Thresholds and context for <see cref="DiscoveryRunner"/>. The defaults are deliberately conservative.</summary>
public sealed class DiscoveryOptions
{
    /// <summary>Inconsistency: the majority form's share of all uses before the minority is flagged (default 0.7).</summary>
    public double InconsistencyMajority { get; set; } = 0.7;

    /// <summary>Inconsistency: fewer uses than this (both forms together) say nothing (default 5).</summary>
    public int InconsistencyMinimumOccurrences { get; set; } = 5;

    /// <summary>Layer leak: the namespace is used in at most this many of the project's files (default 2).</summary>
    public int LayerLeakMaxFiles { get; set; } = 2;

    /// <summary>Layer leak: ...and in at most this share of the project's files (default 0.10).</summary>
    public double LayerLeakMaxFileShare { get; set; } = 0.10;

    /// <summary>Last name segments that mark a core layer, e.g. <c>Contoso.Orders.Domain</c> (case-insensitive).</summary>
    public IList<string> CoreLayerSuffixes { get; } = new List<string> { "Domain", "Core", "Contracts", "Abstractions" };

    /// <summary>Namespace families a core layer shouldn't use (each matches itself and everything below it).</summary>
    public IList<string> InfrastructureNamespaces { get; } = new List<string>
    {
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "System.Data.SqlClient",
        "Microsoft.Data.SqlClient",
        "System.Net.Http",
    };

    /// <summary>Namespaces the sibling comparison never suggests forbidding (each matches itself and below).</summary>
    public IList<string> SiblingIgnoredNamespaces { get; } = new List<string> { "System", "Microsoft.CSharp", "Microsoft.Extensions" };

    /// <summary>Locations kept per suggestion (counts stay exact).</summary>
    public int MaxEvidenceLocations { get; set; } = 50;

    /// <summary>Rules that already exist: a suggestion they cover isn't shown.</summary>
    public IList<Rule> ExistingRules { get; } = new List<Rule>();

    /// <summary>Suggestion ids nobody wants (from <c>.sagaro/dismissed.yaml</c>, see <see cref="DismissalFile"/>).</summary>
    public ISet<string> DismissedIds { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Adds the rules one project runs to <see cref="ExistingRules"/>. A broken rule isn't among them: it flags nothing,
    /// so it mustn't hide a suggestion either. Call it per project, because which rule wins an id depends on the project.
    /// </summary>
    public void AddExistingRules(CompiledRuleSet projectRules)
    {
        HashSet<string> known = new(ExistingRules.Select(r => r.Path), StringComparer.OrdinalIgnoreCase);
        foreach (CompiledRule compiled in projectRules.Rules.Where(r => known.Add(r.Rule.Path)))
        {
            ExistingRules.Add(compiled.Rule);
        }
    }
}
