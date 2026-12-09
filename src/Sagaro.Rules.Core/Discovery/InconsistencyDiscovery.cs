using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Matching;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>
/// "Inconsistency": interchangeable forms counted across the solution. When one side is clearly dominant
/// (<see cref="DiscoveryOptions.InconsistencyMajority"/>), each minority form gets a replace rule.
/// </summary>
internal static class InconsistencyDiscovery
{
    private const string EmptyString = "empty-string";
    private const string Emptiness = "emptiness-check";
    private const string DateTimeNow = "datetime-now";
    private const string DateTimeOffsetNow = "datetimeoffset-now";

    /// <summary>
    /// One form of a family. <see cref="Side"/> groups forms that count together (all the <c>.Count() &gt; 0</c> spellings
    /// are one side); <see cref="Replacement"/> is null when the form is never suggested away from.
    /// </summary>
    private sealed class Form(string family, string key, string side, string display, string match, string? replacement) : IEquatable<Form>
    {
        public string Family { get; } = family;

        public string Key { get; } = key;

        public string Side { get; } = side;

        public string Display { get; } = display;

        public string Match { get; } = match;

        public string? Replacement { get; } = replacement;

        public bool Equals(Form? other) => other is not null && other.Family == Family && other.Key == Key;

        public override bool Equals(object? obj) => Equals(obj as Form);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Family + "|" + Key);
    }

    private static readonly Form EmptyLiteral = new(EmptyString, "literal", "literal", "\"\"", "\"\"", "string.Empty");
    private static readonly Form EmptyField = new(EmptyString, "string-empty", "string-empty", "string.Empty", "string.Empty", "\"\"");
    private static readonly Form DateTimeLocal = new(DateTimeNow, "now", "now", "DateTime.Now", "System.DateTime.Now", "System.DateTime.UtcNow");
    private static readonly Form DateTimeUtc = new(DateTimeNow, "utc-now", "utc-now", "DateTime.UtcNow", "System.DateTime.UtcNow", "System.DateTime.Now");
    private static readonly Form OffsetLocal = new(DateTimeOffsetNow, "now", "now", "DateTimeOffset.Now", "System.DateTimeOffset.Now", "System.DateTimeOffset.UtcNow");
    private static readonly Form OffsetUtc = new(DateTimeOffsetNow, "utc-now", "utc-now", "DateTimeOffset.UtcNow", "System.DateTimeOffset.UtcNow", "System.DateTimeOffset.Now");
    private static readonly Form Any = new(Emptiness, "any", "any", ".Any()", "", null);

    public static IEnumerable<Suggestion> Find(IReadOnlyList<DiscoveryProject> projects, DiscoveryOptions options, CancellationToken cancellationToken)
    {
        Dictionary<Form, List<SyntaxNode>> uses = [];
        foreach (DiscoveryProject project in projects)
        {
            foreach (SyntaxTree tree in project.Compilation.SyntaxTrees)
            {
                if (SourceLocations.IsGenerated(tree))
                {
                    continue;
                }

                SemanticModel? model = null;
                foreach (SyntaxNode node in tree.GetRoot(cancellationToken).DescendantNodes())
                {
                    if (Classify(node, () => model ??= project.Compilation.GetSemanticModel(tree), cancellationToken) is not { } form)
                    {
                        continue;
                    }

                    if (!uses.TryGetValue(form, out List<SyntaxNode>? list))
                    {
                        uses[form] = list = [];
                    }

                    list.Add(node);
                }
            }
        }

        foreach (IGrouping<string, KeyValuePair<Form, List<SyntaxNode>>> family in uses.GroupBy(u => u.Key.Family).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            int total = family.Sum(f => f.Value.Count);
            if (total < options.InconsistencyMinimumOccurrences)
            {
                continue;
            }

            IGrouping<string, KeyValuePair<Form, List<SyntaxNode>>> majority = family
                .GroupBy(f => f.Key.Side)
                .OrderByDescending(s => s.Sum(f => f.Value.Count))
                .ThenBy(s => s.Key, StringComparer.Ordinal)
                .First();
            int majorityCount = majority.Sum(f => f.Value.Count);
            double share = (double)majorityCount / total;
            if (share < options.InconsistencyMajority)
            {
                continue;
            }

            Form majorityForm = majority.First().Key;
            foreach (KeyValuePair<Form, List<SyntaxNode>> minority in family.Where(f => f.Key.Side != majority.Key).OrderBy(f => f.Key.Key, StringComparer.Ordinal))
            {
                if (minority.Key.Replacement is null || SuggestionCoverage.HasRuleMatching(options.ExistingRules, minority.Key.Match))
                {
                    continue;
                }

                yield return Create(minority.Key, minority.Value, majorityForm, total, share, options);
            }
        }
    }

    private static Suggestion Create(Form minority, List<SyntaxNode> nodes, Form majority, int total, double share, DiscoveryOptions options)
    {
        string percent = Math.Round(share * 100, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture) + "%";
        string summary = $"{percent} of {total} uses are {majority.Display}";
        int files = nodes.Select(n => n.SyntaxTree.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        string title = $"Use {majority.Display} instead of {minority.Display}";
        string explanation = $"{summary}, but {SourceLocations.Plural(nodes.Count, "place", "places")} in {SourceLocations.Plural(files, "file", "files")} "
            + $"{(nodes.Count == 1 ? "uses" : "use")} {minority.Display}. Enforce the majority?";
        RuleDraft draft = new()
        {
            Title = title,
            Message = title,
            Match = minority.Match,
            Replace = minority.Replacement,
            CreatedFrom = "discovery (inconsistency: " + summary + ")",
        };
        SuggestionEvidence evidence = new(nodes.Count, total, summary, SourceLocations.Ordered(nodes.Select(SourceLocations.From), options.MaxEvidenceLocations));
        string id = SuggestionFingerprint.Create(SuggestionKind.Inconsistency, minority.Family, minority.Key, majority.Side);
        return new Suggestion(id, SuggestionKind.Inconsistency, title, explanation, evidence, draft, []);
    }

    private static Form? Classify(SyntaxNode node, Func<SemanticModel> model, CancellationToken cancellationToken)
    {
        switch (node)
        {
            case LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal when literal.Token.ValueText.Length == 0:
                return IsInterchangeableContext(literal) ? EmptyLiteral : null;
            case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Empty" } ma:
                return model().GetSymbolInfo(ma, cancellationToken).Symbol is IFieldSymbol { ContainingType.SpecialType: SpecialType.System_String } ? EmptyField : null;
            case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Now" or "UtcNow" } ma:
                return ClassifyNow(ma, model().GetSymbolInfo(ma, cancellationToken).Symbol);
            case InvocationExpressionSyntax inv when CompiledPattern.RightmostName(inv.Expression) == "Any":
                return IsEnumerable(model().GetSymbolInfo(inv, cancellationToken).Symbol, "Any") ? Any : null;
            case BinaryExpressionSyntax binary:
                return ClassifyCountComparison(binary, model, cancellationToken);
            default:
                return null;
        }
    }

    private static Form? ClassifyNow(MemberAccessExpressionSyntax ma, ISymbol? symbol)
    {
        if (symbol is not IPropertySymbol { IsStatic: true } property)
        {
            return null;
        }

        bool utc = property.Name == "UtcNow";
        if (property.ContainingType.SpecialType == SpecialType.System_DateTime)
        {
            return utc ? DateTimeUtc : DateTimeLocal;
        }

        return property.ContainingType.ToDisplayString() == "System.DateTimeOffset" && ma.Name.Identifier.ValueText == property.Name
            ? utc ? OffsetUtc : OffsetLocal
            : null;
    }

    /// <summary><c>x.Count() &gt; 0</c>, <c>x.Count() != 0</c>, <c>x.Count() &gt;= 1</c>, each with or without a predicate.</summary>
    private static Form? ClassifyCountComparison(BinaryExpressionSyntax binary, Func<SemanticModel> model, CancellationToken cancellationToken)
    {
        (string op, int limit)? comparison = binary.Kind() switch
        {
            SyntaxKind.GreaterThanExpression => (">", 0),
            SyntaxKind.NotEqualsExpression => ("!=", 0),
            SyntaxKind.GreaterThanOrEqualExpression => (">=", 1),
            _ => null,
        };
        if (comparison is not { } c
            || binary.Right is not LiteralExpressionSyntax { Token.Value: int value } || value != c.limit
            || binary.Left is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Count" } } count
            || count.ArgumentList.Arguments.Count > 1
            || !IsEnumerable(model().GetSymbolInfo(count, cancellationToken).Symbol, "Count"))
        {
            return null;
        }

        bool predicate = count.ArgumentList.Arguments.Count == 1;
        string call = predicate ? "Count($predicate$)" : "Count()";
        string display = predicate ? "Count(predicate)" : "Count()";
        string key = (predicate ? "count-predicate" : "count") + " " + c.op + " " + c.limit.ToString(CultureInfo.InvariantCulture);
        return new Form(
            Emptiness,
            key,
            "count",
            $".{display} {c.op} {c.limit.ToString(CultureInfo.InvariantCulture)}",
            $"$source$.{call} {c.op} {c.limit.ToString(CultureInfo.InvariantCulture)}",
            predicate ? "$source$.Any($predicate$)" : "$source$.Any()");
    }

    /// <summary>An extension call (<c>x.Any()</c>) to <c>System.Linq.Enumerable</c>.</summary>
    private static bool IsEnumerable(ISymbol? symbol, string name) =>
        symbol is IMethodSymbol { ReducedFrom: { } reduced } && reduced.Name == name && reduced.ContainingType.ToDisplayString() == "System.Linq.Enumerable";

    /// <summary>
    /// False where <c>string.Empty</c> can't replace <c>""</c>: attribute arguments, const initializers, case labels and
    /// patterns, and default parameter values.
    /// </summary>
    private static bool IsInterchangeableContext(LiteralExpressionSyntax literal)
    {
        for (SyntaxNode? n = literal.Parent; n is not null; n = n.Parent)
        {
            switch (n)
            {
                case AttributeArgumentSyntax:
                case CaseSwitchLabelSyntax:
                case ConstantPatternSyntax:
                case ParameterSyntax:
                    return false;
                case FieldDeclarationSyntax field:
                    return !field.Modifiers.Any(SyntaxKind.ConstKeyword);
                case LocalDeclarationStatementSyntax local:
                    return !local.IsConst;
                case StatementSyntax:
                case MemberDeclarationSyntax:
                    return true;
            }
        }

        return true;
    }
}
