using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Matching;

namespace Sagaro.Rules.Core.Inference;

/// <summary>One run of <see cref="RuleInference.Infer"/> over two parsed (and possibly bound) snippets.</summary>
internal sealed class Inferrer
{
    private const int MaxTitleLength = 60;
    private static readonly string[] FallbackNames = ["x", "y", "z", "w", "v", "u"];

    private readonly Snippet _before;
    private readonly Snippet _after;
    private readonly Dictionary<SyntaxNode, string> _keys = [];
    private readonly HashSet<string> _usedNames = new(StringComparer.Ordinal);

    public Inferrer(Snippet before, Snippet after)
    {
        _before = before;
        _after = after;
    }

    public InferenceResult Run(bool contextGiven)
    {
        List<SharedCode> shared = FindShared();
        NamePlaceholders(shared);

        List<(TextSpan Span, string Text)> qualifications = Qualifications(shared);
        string match = Templates.Render(_before, _before.Span, qualifications.Concat(BeforeEdits(shared, typed: true, alternativeFor: null, keep: 0)));
        string replace = Templates.Render(_after, _after.Span, AfterEdits(shared));

        RuleDraft draft = new()
        {
            Title = Title(shared, replace),
            Match = match,
            Replace = replace,
            CreatedFrom = $"{Templates.OneLine(_before.Text(_before.Span))} → {Templates.OneLine(_after.Text(_after.Span))}",
        };
        draft.Message = draft.Title;
        foreach (string ns in Usings(shared))
        {
            draft.Usings.Add(ns);
        }

        List<string> notes = [];
        if (shared.Count == 0)
        {
            notes.Add("The replacement shares no code with the original, so it is inserted exactly as written; make sure it compiles wherever the rule fires.");
        }

        if (contextGiven && _before.Model is null)
        {
            notes.Add("The code couldn't be bound at the given position, so placeholder names are guessed and types are not qualified.");
        }

        (string canonicalMatch, string canonicalReplace) = Templates.Canonicalize(match, replace, _before.Kind);
        return InferenceResult.Success(
            _before.Kind,
            draft,
            [.. shared.Select(Binding)],
            Ambiguities(shared, qualifications, replace),
            notes,
            canonicalMatch,
            canonicalReplace);
    }

    /// <summary>
    /// Anti-unification: the maximal expressions of before that also appear in after (top-down, so the
    /// largest shared expression wins). When after also uses a part of a shared expression on its own,
    /// that expression is split so the part becomes the placeholder instead.
    /// </summary>
    private List<SharedCode> FindShared()
    {
        HashSet<string> afterKeys = new(Values(_after).Select(Key), StringComparer.Ordinal);
        HashSet<string> split = new(StringComparer.Ordinal);
        while (true)
        {
            Dictionary<string, SharedCode> byKey = new(StringComparer.Ordinal);
            List<SharedCode> shared = [];
            foreach (SyntaxNode root in _before.Roots)
            {
                CollectBefore(root, afterKeys, split, byKey, shared);
            }

            List<ExpressionSyntax> leftovers = [];
            foreach (SyntaxNode root in _after.Roots)
            {
                CollectAfter(root, byKey, leftovers);
            }

            HashSet<string> leftoverKeys = new(leftovers.Select(Key), StringComparer.Ordinal);
            bool changed = false;
            foreach (SharedCode code in shared)
            {
                bool partUsedAlone = code.Before[0].DescendantNodes().OfType<ExpressionSyntax>()
                    .Any(e => IsValue(e, _before) && leftoverKeys.Contains(Key(e)));
                if (partUsedAlone && split.Add(code.Key))
                {
                    changed = true;
                }
            }

            if (!changed)
            {
                return [.. shared.Where(c => c.After.Count > 0)];
            }
        }
    }

    private void CollectBefore(SyntaxNode node, HashSet<string> afterKeys, HashSet<string> split, Dictionary<string, SharedCode> byKey, List<SharedCode> shared)
    {
        if (node is ExpressionSyntax e && !IsWholeSnippetOrStatement(e) && IsValue(e, _before))
        {
            string key = Key(e);
            if (afterKeys.Contains(key) && !split.Contains(key))
            {
                if (!byKey.TryGetValue(key, out SharedCode? code))
                {
                    code = new SharedCode(key);
                    byKey[key] = code;
                    shared.Add(code);
                }

                code.Before.Add(e);
                return;
            }
        }

        foreach (SyntaxNode child in node.ChildNodes())
        {
            CollectBefore(child, afterKeys, split, byKey, shared);
        }
    }

    private void CollectAfter(SyntaxNode node, Dictionary<string, SharedCode> byKey, List<ExpressionSyntax> leftovers)
    {
        if (node is ExpressionSyntax e && IsValue(e, _after))
        {
            if (byKey.TryGetValue(Key(e), out SharedCode? code))
            {
                code.After.Add(e);
                return;
            }

            leftovers.Add(e);
        }

        foreach (SyntaxNode child in node.ChildNodes())
        {
            CollectAfter(child, byKey, leftovers);
        }
    }

    /// <summary>A pattern that is only a placeholder (<c>$x$</c> or <c>$x$;</c>) would match everything.</summary>
    private bool IsWholeSnippetOrStatement(ExpressionSyntax e) => _before.Roots.Contains(e) || e.Parent is ExpressionStatementSyntax;

    private static IEnumerable<ExpressionSyntax> Values(Snippet snippet) =>
        snippet.Roots.SelectMany(r => r.DescendantNodesAndSelf()).OfType<ExpressionSyntax>().Where(e => IsValue(e, snippet));

    private static bool IsValue(ExpressionSyntax e, Snippet snippet) => SyntaxRoles.IsValue(e, snippet.Model, CancellationToken.None);

    private string Key(SyntaxNode node)
    {
        if (!_keys.TryGetValue(node, out string? key))
        {
            key = node.NormalizeWhitespace().ToFullString();
            _keys[node] = key;
        }

        return key;
    }

    /// <summary>
    /// With a semantic model: the parameter the code is passed to (in before, then in after), with a type
    /// constraint when that parameter's type is exact. Otherwise a name derived from the code, then x, y, z, ….
    /// </summary>
    private void NamePlaceholders(List<SharedCode> shared)
    {
        foreach (SharedCode code in shared)
        {
            string? name = null;
            if (_before.Model is { } beforeModel)
            {
                foreach (ExpressionSyntax e in code.Before)
                {
                    if (ParameterFor(e, beforeModel) is { } parameter)
                    {
                        name = parameter.Name;
                        code.Type = TypeConstraintFor(e, parameter, beforeModel);
                        break;
                    }
                }
            }

            if (name is null && _after.Model is { } afterModel)
            {
                name = code.After.Select(e => ParameterFor(e, afterModel)?.Name).FirstOrDefault(n => n is not null);
            }

            name = Sanitize(name ?? DerivedName(code.Before[0])) ?? FallbackNames.Concat(Enumerable.Range(1, 10_000).Select(i => "p" + i.ToString(CultureInfo.InvariantCulture)))
                .First(n => !_usedNames.Contains(n));
            code.Name = Unique(name, _usedNames);
        }
    }

    private static IParameterSymbol? ParameterFor(ExpressionSyntax e, SemanticModel model)
    {
        if (e.Parent is ArgumentSyntax argument && argument.Parent is BaseArgumentListSyntax list && list.Parent is ExpressionSyntax call)
        {
            ImmutableArray<IParameterSymbol> parameters = Bound(call, model) switch
            {
                IMethodSymbol m => m.Parameters,
                IPropertySymbol p => p.Parameters,
                _ => ImmutableArray<IParameterSymbol>.Empty,
            };
            if (parameters.IsDefaultOrEmpty)
            {
                return null;
            }

            if (argument.NameColon is { } nameColon)
            {
                return parameters.FirstOrDefault(p => p.Name == nameColon.Name.Identifier.ValueText);
            }

            int index = list.Arguments.IndexOf(argument);
            IParameterSymbol last = parameters[parameters.Length - 1];
            return index < parameters.Length ? parameters[index] : last.IsParams ? last : null;
        }

        if (e.Parent is MemberAccessExpressionSyntax access && access.Expression == e
            && access.Parent is InvocationExpressionSyntax invocation && invocation.Expression == access
            && Bound(invocation, model) is IMethodSymbol { ReducedFrom: { } extension })
        {
            return extension.Parameters[0];
        }

        return null;
    }

    private static ISymbol? Bound(SyntaxNode node, SemanticModel model)
    {
        SymbolInfo info = model.GetSymbolInfo(node, CancellationToken.None);
        return info.Symbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] : null);
    }

    /// <summary>
    /// The parameter's type, when the argument satisfies it as a constraint (identity, reference or boxing conversion).
    /// Not for <c>object</c> (it says nothing), <c>dynamic</c>, or types that mention a type parameter.
    /// </summary>
    private static string? TypeConstraintFor(ExpressionSyntax e, IParameterSymbol parameter, SemanticModel model)
    {
        ITypeSymbol type = parameter.Type;
        if (type.TypeKind is TypeKind.Error or TypeKind.Dynamic || type.SpecialType == SpecialType.System_Object || ContainsTypeParameter(type))
        {
            return null;
        }

        string name = TypeNames.Of(type);
        TypeConstraint? constraint = TypeConstraint.Resolve(model.Compilation, new Placeholder("value", name), out _);
        return constraint is not null && constraint.IsSatisfiedBy(model.Compilation, model.GetTypeInfo(e, CancellationToken.None).Type) ? name : null;
    }

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter),
        _ => false,
    };

    private static string? DerivedName(ExpressionSyntax e) => e switch
    {
        IdentifierNameSyntax id => id.Identifier.ValueText,
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        InvocationExpressionSyntax invocation => CompiledPattern.RightmostName(invocation.Expression),
        _ => null,
    };

    /// <summary>camelCase, letters/digits/underscore only; null when nothing usable is left.</summary>
    private static string? Sanitize(string? name)
    {
        if (name is null)
        {
            return null;
        }

        StringBuilder clean = new();
        foreach (char c in name.TrimStart('_', '@'))
        {
            if (c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_')
            {
                clean.Append(c);
            }
        }

        string result = clean.ToString();
        if (result.Length == 0 || char.IsDigit(result[0]))
        {
            return null;
        }

        return result.All(c => !char.IsLower(c)) ? result.ToLowerInvariant() : char.ToLowerInvariant(result[0]) + result.Substring(1);
    }

    private static string Unique(string name, HashSet<string> used)
    {
        if (used.Add(name))
        {
            return name;
        }

        for (int i = 2; ; i++)
        {
            string candidate = name + i.ToString(CultureInfo.InvariantCulture);
            if (used.Add(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>
    /// Placeholder text for each before occurrence. With <paramref name="alternativeFor"/>, only occurrence
    /// <paramref name="keep"/> of that code keeps the placeholder; its other occurrences get fresh ones.
    /// </summary>
    private IEnumerable<(TextSpan Span, string Text)> BeforeEdits(List<SharedCode> shared, bool typed, SharedCode? alternativeFor, int keep)
    {
        HashSet<string> used = new(_usedNames, StringComparer.Ordinal);
        foreach (SharedCode code in shared)
        {
            for (int i = 0; i < code.Before.Count; i++)
            {
                bool first = code == alternativeFor ? i == keep : i == 0;
                string name = code == alternativeFor && i != keep ? Unique(code.Name, used) : code.Name;
                string text = first && typed && code.Type is not null ? $"${name}:{code.Type}$" : $"${name}$";
                yield return (code.Before[i].Span, text);
            }
        }
    }

    private IEnumerable<(TextSpan Span, string Text)> AfterEdits(List<SharedCode> shared)
    {
        foreach (SharedCode code in shared)
        {
            foreach (ExpressionSyntax e in code.After)
            {
                // The engine parenthesizes bound code when needed, so "(a ?? b).X()" becomes "$x$.X()".
                SyntaxNode outer = e;
                while (outer.Parent is ParenthesizedExpressionSyntax parens && _after.Span.Contains(parens.Span))
                {
                    outer = parens;
                }

                yield return (outer.Span, $"${code.Name}$");
            }
        }
    }

    /// <summary>With a semantic model, types and static receivers in before are fully qualified so <c>match</c> works from any file.</summary>
    private List<(TextSpan Span, string Text)> Qualifications(List<SharedCode> shared)
    {
        List<(TextSpan Span, string Text)> edits = [];
        if (_before.Model is not { } model)
        {
            return edits;
        }

        HashSet<SyntaxNode> placeholders = [.. shared.SelectMany(c => c.Before)];

        void Visit(SyntaxNode node)
        {
            if (placeholders.Contains(node))
            {
                return;
            }

            if (node is SimpleNameSyntax or MemberAccessExpressionSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax
                && !SyntaxRoles.IsNamePart((ExpressionSyntax)node)
                && node is not IdentifierNameSyntax { IsVar: true }
                && Bound(node, model) is INamedTypeSymbol { TypeKind: not TypeKind.Error } type)
            {
                edits.Add((node.Span, TypeNames.Of(type)));
                return;
            }

            foreach (SyntaxNode child in node.ChildNodes())
            {
                Visit(child);
            }
        }

        foreach (SyntaxNode root in _before.Roots)
        {
            Visit(root);
        }

        return edits;
    }

    /// <summary>
    /// Namespaces the replacement needs: of types it names, and of extension methods it calls. A name that doesn't
    /// bind at the position (e.g. a wrapper whose namespace isn't imported yet) is looked up in the compilation's source.
    /// </summary>
    private SortedSet<string> Usings(List<SharedCode> shared)
    {
        SortedSet<string> namespaces = new(StringComparer.Ordinal);
        if (_after.Model is not { } model)
        {
            return namespaces;
        }

        HashSet<SyntaxNode> placeholders = [.. shared.SelectMany(c => c.After)];

        void Add(INamespaceSymbol? ns)
        {
            if (ns is { IsGlobalNamespace: false })
            {
                namespaces.Add(ns.ToDisplayString());
            }
        }

        void AddUnique(IEnumerable<INamespaceSymbol> candidates)
        {
            List<INamespaceSymbol> distinct = candidates.Distinct<INamespaceSymbol>(SymbolEqualityComparer.Default).ToList();
            if (distinct.Count == 1)
            {
                Add(distinct[0]);
            }
        }

        void Visit(SyntaxNode node)
        {
            if (placeholders.Contains(node))
            {
                return;
            }

            if (node is SimpleNameSyntax name && !SyntaxRoles.IsNamePart(name))
            {
                ISymbol? symbol = Bound(name, model);
                if (symbol is INamedTypeSymbol type)
                {
                    while (type.ContainingType is { } outer)
                    {
                        type = outer;
                    }

                    Add(type.ContainingNamespace);
                }
                else if (symbol is null)
                {
                    AddUnique(model.Compilation.GetSymbolsWithName(n => n == name.Identifier.ValueText, SymbolFilter.Type, CancellationToken.None)
                        .Select(s => s.ContainingNamespace));
                }
            }

            if (node is InvocationExpressionSyntax invocation)
            {
                ISymbol? symbol = Bound(invocation, model);
                if (symbol is IMethodSymbol { ReducedFrom: not null } extension)
                {
                    Add(extension.ContainingNamespace);
                }
                else if (symbol is null && invocation.Expression is MemberAccessExpressionSyntax access)
                {
                    AddUnique(model.Compilation.GetSymbolsWithName(n => n == access.Name.Identifier.ValueText, SymbolFilter.Member, CancellationToken.None)
                        .OfType<IMethodSymbol>()
                        .Where(m => m.IsExtensionMethod)
                        .Select(m => m.ContainingNamespace));
                }
            }

            foreach (SyntaxNode child in node.ChildNodes())
            {
                Visit(child);
            }
        }

        foreach (SyntaxNode root in _after.Roots)
        {
            Visit(root);
        }

        return namespaces;
    }

    /// <summary>"Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace", in the user's own spelling.</summary>
    private string Title(List<SharedCode> shared, string replace)
    {
        IEnumerable<(TextSpan Span, string Text)> edits = BeforeEdits(shared, typed: false, alternativeFor: null, keep: 0);
        TextSpan span = _before.Kind == SnippetKind.Expression && _before.Roots[0] is InvocationExpressionSyntax invocation
            ? invocation.Expression.Span
            : _before.Span;
        return $"Use {Short(replace)} instead of {Short(Templates.Render(_before, span, edits))}";

        static string Short(string code)
        {
            string line = Templates.OneLine(code).TrimEnd(';');
            return line.Length <= MaxTitleLength ? line : line.Substring(0, MaxTitleLength - 3) + "...";
        }
    }

    private InferredBinding Binding(SharedCode code) => new(
        code.Name,
        code.Type,
        code.Before[0].ToString(),
        [.. code.Before.Select(e => _before.ToCallerSpan(e.Span))],
        [.. code.After.Select(e => _after.ToCallerSpan(e.Span))]);

    private List<InferenceAmbiguity> Ambiguities(List<SharedCode> shared, List<(TextSpan Span, string Text)> qualifications, string replace)
    {
        List<InferenceAmbiguity> ambiguities = [];
        foreach (SharedCode code in shared.Where(c => c.Before.Count > 1))
        {
            List<InferenceAlternative> alternatives =
            [
                new($"Every occurrence of {code.Before[0]} must be the same code", Match(null, 0), replace),
            ];
            for (int keep = 0; keep < code.Before.Count; keep++)
            {
                alternatives.Add(new(
                    $"Only occurrence {(keep + 1).ToString(CultureInfo.InvariantCulture)} is ${code.Name}$; the others can be any expression",
                    Match(code, keep),
                    replace));
            }

            ambiguities.Add(new InferenceAmbiguity(code.Name, code.Before[0].ToString(), [.. code.Before.Select(e => _before.ToCallerSpan(e.Span))], alternatives));
        }

        return ambiguities;

        string Match(SharedCode? alternativeFor, int keep) =>
            Templates.Render(_before, _before.Span, qualifications.Concat(BeforeEdits(shared, typed: true, alternativeFor, keep)));
    }
}
