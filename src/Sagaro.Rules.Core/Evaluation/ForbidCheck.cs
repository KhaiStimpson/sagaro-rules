using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>
/// Layer rules (<c>forbid</c>) for one syntax tree. Only name nodes are checked (identifiers and generic names: types,
/// members, namespaces, attributes, <c>using</c> directives, <c>typeof</c>, extension calls), each by its symbol's
/// namespace, cached per namespace. A dotted chain (<c>Microsoft.EntityFrameworkCore.DbContext</c>) is reported once,
/// at its rightmost forbidden name, spanning the type or namespace qualification in front of it.
/// </summary>
internal sealed class ForbidCheck
{
    private readonly IReadOnlyList<CompiledRule> _rules;
    private readonly SemanticModel _model;
    private readonly string _project;
    private readonly Dictionary<INamespaceSymbol, (CompiledRule Rule, string Namespace)?> _namespaces = new(SymbolEqualityComparer.Default);
    private readonly List<(SimpleNameSyntax Name, CompiledRule Rule, string Namespace, ISymbol Symbol)> _hits = [];
    private readonly HashSet<SimpleNameSyntax> _hitNames = [];

    public ForbidCheck(IReadOnlyList<CompiledRule> rules, SemanticModel model, string? projectAssemblyName)
    {
        _rules = rules;
        _model = model;
        _project = projectAssemblyName ?? "This project";
    }

    /// <summary>Records <paramref name="name"/> when it refers to something in a forbidden namespace.</summary>
    public void Visit(SimpleNameSyntax name, CancellationToken cancellationToken)
    {
        if (name is IdentifierNameSyntax { IsVar: true } || name.Identifier.ValueText == "nameof" || IsDeclaredNamespaceName(name))
        {
            return;
        }

        SymbolInfo info = _model.GetSymbolInfo(name, cancellationToken);
        ISymbol? symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
        if (symbol is null || NamespaceOf(symbol) is not { } ns || Forbidden(ns) is not { } hit)
        {
            return;
        }

        _hits.Add((name, hit.Rule, hit.Namespace, symbol));
        _hitNames.Add(name);
    }

    /// <summary>One finding per reported chain, after the whole tree has been visited.</summary>
    public IEnumerable<RuleFinding> Findings()
    {
        foreach ((SimpleNameSyntax name, CompiledRule rule, string ns, ISymbol symbol) in _hits)
        {
            if (HasForbiddenNameToTheRight(name))
            {
                continue;
            }

            SyntaxNode node = ReportNode(name);
            string message = rule.Rule.Message is { Length: > 0 } m
                ? MessagePlaceholders.Fill(m, new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = Display(symbol), ["namespace"] = ns, ["project"] = _project })
                : $"{_project} must not use {ns} ({Display(symbol)}).";
            yield return new RuleFinding(rule.Rule, node, message, null, ImmutableArray<string>.Empty, node.Span, ImmutableArray<string>.Empty);
        }
    }

    private (CompiledRule Rule, string Namespace)? Forbidden(INamespaceSymbol ns)
    {
        if (_namespaces.TryGetValue(ns, out (CompiledRule, string)? cached))
        {
            return cached;
        }

        string name = ns.ToDisplayString();
        (CompiledRule, string)? result = null;
        foreach (CompiledRule rule in _rules)
        {
            string? forbidden = rule.Rule.Forbid!.Namespaces.Select(n => n.Trim()).FirstOrDefault(n => n.Length > 0
                && (name == n || name.StartsWith(n + ".", StringComparison.Ordinal)));
            if (forbidden is not null)
            {
                result = (rule, forbidden);
                break;
            }
        }

        _namespaces[ns] = result;
        return result;
    }

    private static INamespaceSymbol? NamespaceOf(ISymbol symbol) => symbol switch
    {
        INamespaceSymbol { IsGlobalNamespace: false } ns => ns,
        IArrayTypeSymbol array => NamespaceOf(array.ElementType),
        INamedTypeSymbol type => type.ContainingNamespace,
        IMethodSymbol method => (method.ReducedFrom ?? method).ContainingType?.ContainingNamespace,
        IPropertySymbol or IFieldSymbol or IEventSymbol => symbol.ContainingType?.ContainingNamespace,
        _ => null,
    };

    private static string Display(ISymbol symbol) => symbol switch
    {
        INamespaceSymbol ns => ns.ToDisplayString(),
        INamedTypeSymbol type => type.Name,
        IMethodSymbol { MethodKind: MethodKind.Constructor } ctor => ctor.ContainingType.Name,
        IMethodSymbol method => (method.ReducedFrom ?? method).ContainingType.Name + "." + method.Name,
        _ => symbol.ContainingType is { } type ? type.Name + "." + symbol.Name : symbol.Name,
    };

    /// <summary>The name in <c>namespace Microsoft.EntityFrameworkCore.X</c> declares a namespace; it doesn't use one.</summary>
    private static bool IsDeclaredNamespaceName(SimpleNameSyntax name)
    {
        SyntaxNode node = name;
        while (node.Parent is QualifiedNameSyntax)
        {
            node = node.Parent;
        }

        return node.Parent is BaseNamespaceDeclarationSyntax ns && ns.Name == node;
    }

    /// <summary>Is there a forbidden name further right in the same dotted chain (so that one is reported instead)?</summary>
    private bool HasForbiddenNameToTheRight(SimpleNameSyntax name)
    {
        SyntaxNode node = name;
        while (node.Parent is { } parent)
        {
            SimpleNameSyntax? right = parent switch
            {
                QualifiedNameSyntax q when q.Left == node => q.Right,
                AliasQualifiedNameSyntax a when a.Alias == node => a.Name,
                MemberAccessExpressionSyntax m when m.Expression == node => m.Name,
                QualifiedNameSyntax or AliasQualifiedNameSyntax or MemberAccessExpressionSyntax => null, // node is the right part: keep climbing
                _ => name,
            };
            if (right == name)
            {
                return false;
            }

            if (right is not null && _hitNames.Contains(right))
            {
                return true;
            }

            node = parent;
        }

        return false;
    }

    /// <summary>The name with the type or namespace qualification in front of it (<c>q.AsNoTracking</c> reports only <c>AsNoTracking</c>).</summary>
    private SyntaxNode ReportNode(SimpleNameSyntax name)
    {
        SyntaxNode node = name;
        while (true)
        {
            switch (node.Parent)
            {
                case QualifiedNameSyntax q when q.Right == node:
                    node = q;
                    continue;
                case AliasQualifiedNameSyntax a when a.Name == node:
                    node = a;
                    continue;
                case MemberAccessExpressionSyntax m when m.Name == node && m.IsKind(SyntaxKind.SimpleMemberAccessExpression)
                    && _model.GetSymbolInfo(m.Expression).Symbol is INamespaceOrTypeSymbol:
                    node = m;
                    continue;
                default:
                    return node;
            }
        }
    }
}
