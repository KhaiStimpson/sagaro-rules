using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Matching;

/// <summary>
/// Matches a pattern against a candidate node in three steps: a structural walk (placeholders bind), type
/// constraints, then a semantic check. The structural walk records each call, member access, <c>new</c> and attribute
/// it pairs up; the semantic check binds each of those speculatively at the candidate's position, with the bound code
/// plugged in, and compares symbols with the candidate's. That is what makes <c>string.</c>, <c>String.</c>,
/// <c>System.String.</c> and <c>using static</c> forms all match the same rule, and lookalikes not match.
/// </summary>
public static class Matcher
{
    public static MatchResult? TryMatch(CompiledPattern pattern, SyntaxNode candidate, SemanticModel model, CancellationToken cancellationToken)
    {
        MatchState state = new(pattern, model);
        if (!MatchRoot(state, candidate))
        {
            return null;
        }

        // Type constraints ($x:string$): the bound code's type converts to the constraint (see TypeConstraint).
        foreach (KeyValuePair<string, ExpressionSyntax> pair in state.Bindings)
        {
            Placeholder placeholder = pattern.Placeholders[pair.Key];
            if (placeholder.Type is null)
            {
                continue;
            }

            TypeConstraint? constraint = pattern.ConstraintsIn(model.Compilation)[pair.Key].Constraint;
            if (constraint is null || !constraint.IsSatisfiedBy(model.Compilation, model.GetTypeInfo(pair.Value, cancellationToken).Type))
            {
                return null;
            }
        }

        foreach ((SyntaxNode patternNode, SyntaxNode candidateNode) in state.Pairs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!SameMeaning(state, patternNode, candidateNode, candidate.SpanStart, cancellationToken))
            {
                return null;
            }
        }

        return new MatchResult(state.Bindings.ToDictionary(p => pattern.Placeholders[p.Key].Name, p => p.Value));
    }

    /// <summary>The structural step alone (no semantics): placeholder name → bound code, or null when the shapes differ.</summary>
    internal static IReadOnlyDictionary<string, ExpressionSyntax>? TryMatchStructure(CompiledPattern pattern, SyntaxNode candidate)
    {
        MatchState state = new(pattern, model: null);
        return MatchRoot(state, candidate)
            ? state.Bindings.ToDictionary(p => pattern.Placeholders[p.Key].Name, p => p.Value)
            : null;
    }

    /// <summary>Same declaration, ignoring generic construction and extension-method reduction.</summary>
    public static bool SameSymbol(ISymbol? a, ISymbol? b)
    {
        if (a is null || b is null)
        {
            return false;
        }

        return SymbolEqualityComparer.Default.Equals(Normalize(a), Normalize(b));

        static ISymbol Normalize(ISymbol s) => s is IMethodSymbol m ? (m.ReducedFrom ?? m).OriginalDefinition : s.OriginalDefinition;
    }

    /// <summary>Wraps complex expressions in parentheses so they are safe to splice anywhere.</summary>
    public static ExpressionSyntax Parenthesize(ExpressionSyntax expression)
    {
        ExpressionSyntax e = expression.WithoutTrivia();
        return e is IdentifierNameSyntax or GenericNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax
            or LiteralExpressionSyntax or ElementAccessExpressionSyntax or ThisExpressionSyntax or BaseExpressionSyntax
            or ParenthesizedExpressionSyntax or PredefinedTypeSyntax or ObjectCreationExpressionSyntax
            or QualifiedNameSyntax or AliasQualifiedNameSyntax or ArrayTypeSyntax or NullableTypeSyntax or TupleTypeSyntax or PointerTypeSyntax
            ? e
            : SyntaxFactory.ParenthesizedExpression(e);
    }

    /// <summary>
    /// Fills a template (<c>replace</c> or <c>message</c>) with bound code. A placeholder that stands alone, or as a
    /// whole argument (<c>F($x$)</c>), is filled as is; anywhere else complex code is parenthesised (<c>(a ?? b).IsBlank()</c>).
    /// </summary>
    public static string Fill(string template, MatchResult match) =>
        CompiledPattern.PlaceholderRegex.Replace(template, m =>
        {
            if (!match.Bindings.TryGetValue(m.Groups[1].Value, out ExpressionSyntax? bound))
            {
                return m.Value;
            }

            return StandsAlone(template, m.Index, m.Index + m.Length) ? bound.WithoutTrivia().ToString() : Parenthesize(bound).ToString();
        });

    private static bool StandsAlone(string template, int start, int end)
    {
        int before = start - 1;
        while (before >= 0 && char.IsWhiteSpace(template[before]))
        {
            before--;
        }

        int after = end;
        while (after < template.Length && char.IsWhiteSpace(template[after]))
        {
            after++;
        }

        bool openLeft = before < 0 || template[before] is '(' or ',' or '[';
        bool openRight = after >= template.Length || template[after] is ')' or ',' or ']' or ';';
        return openLeft && openRight;
    }

    private static bool MatchRoot(MatchState state, SyntaxNode candidate)
    {
        CompiledPattern p = state.Pattern;
        switch (p.Kind)
        {
            case PatternRootKind.MemberAccess when candidate is ExpressionSyntax e:
                return MatchCallee(state, (ExpressionSyntax)p.Root, e) && state.Pair(p.Root, candidate);
            case PatternRootKind.Identifier:
                return candidate is SimpleNameSyntax s && s.Identifier.ValueText == p.KeyName && state.Pair(p.Root, candidate);
            case PatternRootKind.Attribute:
                return candidate is AttributeSyntax attribute && MatchAttribute(state, (AttributeSyntax)p.Root, attribute);
            default:
                return Match(state, p.Root, candidate);
        }
    }

    private static bool Match(MatchState state, SyntaxNode pat, SyntaxNode cand)
    {
        CompiledPattern p = state.Pattern;
        if (pat is IdentifierNameSyntax pid)
        {
            if (p.IsPlaceholder(pid))
            {
                return Bind(state, pid.Identifier.ValueText, cand);
            }

            if (state.Renames.TryGetValue(pid.Identifier.ValueText, out string? renamed))
            {
                return cand is IdentifierNameSyntax cid && cid.Identifier.ValueText == renamed;
            }
        }

        // { s; } and s are the same body.
        if (pat is BlockSyntax { Statements.Count: 1 } pb && cand is StatementSyntax and not BlockSyntax)
        {
            return Match(state, pb.Statements[0], cand);
        }

        if (cand is BlockSyntax { Statements.Count: 1 } cb && pat is StatementSyntax and not BlockSyntax)
        {
            return Match(state, pat, cb.Statements[0]);
        }

        while (cand is ParenthesizedExpressionSyntax cp && pat is not ParenthesizedExpressionSyntax)
        {
            cand = cp.Expression;
        }

        while (pat is ParenthesizedExpressionSyntax pp && cand is not ParenthesizedExpressionSyntax)
        {
            pat = pp.Expression;
        }

        switch (pat)
        {
            case InvocationExpressionSyntax pi:
                return cand is InvocationExpressionSyntax ci
                    && MatchCallee(state, pi.Expression, ci.Expression)
                    && MatchArguments(state, pi.ArgumentList.Arguments, ci.ArgumentList.Arguments, ci)
                    && (IsNameOf(pi) || state.Pair(pi, ci));

            case ObjectCreationExpressionSyntax po when cand is ObjectCreationExpressionSyntax co:
                return MatchType(state, po.Type, co.Type)
                    && MatchArguments(state, po.ArgumentList?.Arguments ?? default, co.ArgumentList?.Arguments ?? default, co)
                    && MatchInitializer(state, po.Initializer, co.Initializer)
                    && state.Pair(po, co);

            case ObjectCreationExpressionSyntax po when cand is ImplicitObjectCreationExpressionSyntax ic:
                // new() takes its type from the context, so only the semantic check can say which type it is.
                return state.Model is not null
                    && !po.Type.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(p.IsPlaceholder)
                    && MatchArguments(state, po.ArgumentList?.Arguments ?? default, ic.ArgumentList.Arguments, ic)
                    && MatchInitializer(state, po.Initializer, ic.Initializer)
                    && state.Pair(po, ic);

            case ObjectCreationExpressionSyntax:
                return false;

            case MemberAccessExpressionSyntax pm:
                return cand is ExpressionSyntax ce && MatchCallee(state, pm, ce) && state.Pair(pm, cand);

            case BinaryExpressionSyntax binaryPattern when cand is BinaryExpressionSyntax binaryCandidate:
                return MatchBinary(state, binaryPattern, binaryCandidate);
        }

        if (pat.RawKind != cand.RawKind)
        {
            return false;
        }

        ChildSyntaxList pc = pat.ChildNodesAndTokens();
        ChildSyntaxList cc = cand.ChildNodesAndTokens();
        if (pc.Count != cc.Count)
        {
            return false;
        }

        for (int i = 0; i < pc.Count; i++)
        {
            if (pc[i].IsNode != cc[i].IsNode)
            {
                return false;
            }

            if (pc[i].IsNode)
            {
                if (!Match(state, pc[i].AsNode()!, cc[i].AsNode()!))
                {
                    return false;
                }
            }
            else if (!MatchToken(state, pc[i].AsToken(), cc[i].AsToken()))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Tokens compare by text, except a name the pattern declares (a lambda parameter, a local): any name matches it,
    /// and later uses of the pattern's name must use the candidate's (alpha-equivalence).
    /// </summary>
    private static bool MatchToken(MatchState state, SyntaxToken pat, SyntaxToken cand)
    {
        if (pat.IsKind(SyntaxKind.IdentifierToken) && cand.IsKind(SyntaxKind.IdentifierToken) && pat.Parent is not SimpleNameSyntax)
        {
            state.Renames[pat.ValueText] = cand.ValueText;
            return true;
        }

        return pat.RawKind == cand.RawKind && pat.ValueText == cand.ValueText;
    }

    private static bool Bind(MatchState state, string key, SyntaxNode cand)
    {
        if (cand is not ExpressionSyntax ce)
        {
            return false;
        }

        if (state.Bindings.TryGetValue(key, out ExpressionSyntax? existing))
        {
            return SyntaxFactory.AreEquivalent(existing, ce);
        }

        state.Bindings[key] = ce;
        return true;
    }

    /// <summary>
    /// <c>new T { X = 1 }</c> still creates a <c>T</c>, so a ban rule written without an initializer reports it; a replace
    /// rule would drop the initializer, so it needs one in its pattern.
    /// </summary>
    private static bool MatchInitializer(MatchState state, InitializerExpressionSyntax? pat, InitializerExpressionSyntax? cand) =>
        pat is null ? cand is null || !state.Pattern.Rule.IsReplaceRule : cand is not null && Match(state, pat, cand);

    /// <summary><c>a == b</c> also matches <c>b == a</c>, and <c>a &gt; b</c> matches <c>b &lt; a</c>.</summary>
    private static bool MatchBinary(MatchState state, BinaryExpressionSyntax pat, BinaryExpressionSyntax cand)
    {
        SyntaxKind patKind = pat.Kind();
        SyntaxKind candKind = cand.Kind();
        MatchState.Snapshot snapshot = state.Save();
        if (patKind == candKind && Match(state, pat.Left, cand.Left) && Match(state, pat.Right, cand.Right))
        {
            return true;
        }

        state.Restore(snapshot);
        return PatternKeys.Mirror(patKind) == candKind && Match(state, pat.Left, cand.Right) && Match(state, pat.Right, cand.Left);
    }

    /// <summary>
    /// Matches the "callee" part (e.g. <c>string.IsNullOrWhiteSpace</c>) by name. Receivers that are type or namespace
    /// names are left to the semantic check, so <c>String.X</c>, <c>System.String.X</c> and a bare <c>X</c> under
    /// <c>using static</c> all pass here; any other receiver (a placeholder, a call) is matched structurally.
    /// </summary>
    private static bool MatchCallee(MatchState state, ExpressionSyntax pat, ExpressionSyntax cand)
    {
        CompiledPattern p = state.Pattern;
        switch (pat)
        {
            case MemberAccessExpressionSyntax pm:
                bool receiverIsStatic = IsStaticQualifier(state, pm.Expression);
                switch (cand)
                {
                    case MemberAccessExpressionSyntax cm when cm.RawKind == pm.RawKind:
                        return MatchName(state, pm.Name, cm.Name) && (receiverIsStatic || Match(state, pm.Expression, cm.Expression));

                    case SimpleNameSyntax cs:
                        // using static / implicit receiver: only valid when the pattern's receiver is a type.
                        return receiverIsStatic && MatchName(state, pm.Name, cs);

                    case MemberBindingExpressionSyntax mb when !p.Rule.IsReplaceRule:
                        // a?.M() still calls M, so a ban rule written with '.' reports it; a replace rule needs '?.' in its pattern.
                        return MatchName(state, pm.Name, mb.Name)
                            && (receiverIsStatic || (ConditionalReceiver(mb) is { } receiver && Match(state, pm.Expression, receiver)));

                    default:
                        return false;
                }

            case SimpleNameSyntax ps when !(ps is IdentifierNameSyntax pid && (p.IsPlaceholder(pid) || state.Renames.ContainsKey(pid.Identifier.ValueText))):
                return RightmostSimpleName(cand) is { } name && MatchName(state, ps, name);

            default:
                return Match(state, pat, cand);
        }
    }

    /// <summary>Same identifier; a pattern with type arguments needs the same number, each matched (placeholders bind types).</summary>
    private static bool MatchName(MatchState state, SimpleNameSyntax pat, SimpleNameSyntax cand)
    {
        if (pat.Identifier.ValueText != cand.Identifier.ValueText)
        {
            return false;
        }

        if (pat is not GenericNameSyntax pg)
        {
            return true;
        }

        if (cand is not GenericNameSyntax cg || cg.TypeArgumentList.Arguments.Count != pg.TypeArgumentList.Arguments.Count)
        {
            return false;
        }

        for (int i = 0; i < pg.TypeArgumentList.Arguments.Count; i++)
        {
            if (!Match(state, pg.TypeArgumentList.Arguments[i], cg.TypeArgumentList.Arguments[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Created types: same simple name (spelling is left to the semantic check) and matching type arguments.</summary>
    private static bool MatchType(MatchState state, TypeSyntax pat, TypeSyntax cand) =>
        RightmostSimpleTypeName(pat) is { } pn && RightmostSimpleTypeName(cand) is { } cn && MatchName(state, pn, cn);

    private static SimpleNameSyntax? RightmostSimpleTypeName(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax q => q.Right,
        AliasQualifiedNameSyntax a => a.Name,
        SimpleNameSyntax s => s,
        _ => null,
    };

    private static SimpleNameSyntax? RightmostSimpleName(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax ma => ma.Name,
        MemberBindingExpressionSyntax mb => mb.Name,
        SimpleNameSyntax sn => sn,
        _ => null,
    };

    /// <summary>A type or namespace name (<c>string</c>, <c>System.String</c>, <c>Str</c>), with no placeholders: left to the semantic check.</summary>
    private static bool IsStaticQualifier(MatchState state, ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax id => !state.Pattern.IsPlaceholder(id) && !state.Pattern.DeclaredNames.Contains(id.Identifier.ValueText),
        PredefinedTypeSyntax or AliasQualifiedNameSyntax => true,
        GenericNameSyntax g => !g.DescendantNodes().OfType<IdentifierNameSyntax>().Any(state.Pattern.IsPlaceholder),
        MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } ma => IsStaticQualifier(state, ma.Expression) && IsStaticQualifier(state, ma.Name),
        _ => false,
    };

    /// <summary>
    /// Arguments match by parameter, not position: <c>Round(digits: 2, value: x)</c> matches <c>Round($value$, $digits$)</c>.
    /// An optional parameter the pattern leaves out matches a call that leaves it out or passes its default value.
    /// Without a semantic model (or when the call doesn't bind) arguments match by position.
    /// </summary>
    private static bool MatchArguments(MatchState state, SeparatedSyntaxList<ArgumentSyntax> pat, SeparatedSyntaxList<ArgumentSyntax> cand, ExpressionSyntax candidateCall)
    {
        bool named = pat.Any(a => a.NameColon is not null) || cand.Any(a => a.NameColon is not null);
        if (!named && pat.Count == cand.Count)
        {
            for (int i = 0; i < pat.Count; i++)
            {
                if (!MatchArgument(state, pat[i], cand[i]))
                {
                    return false;
                }
            }

            return true;
        }

        if (state.Model?.GetSymbolInfo(candidateCall).Symbol is not IMethodSymbol method
            || ByParameter(method, pat) is not { } patByParameter
            || ByParameter(method, cand) is not { } candByParameter)
        {
            return false;
        }

        foreach (IParameterSymbol parameter in method.Parameters)
        {
            patByParameter.TryGetValue(parameter.Ordinal, out ArgumentSyntax? pa);
            candByParameter.TryGetValue(parameter.Ordinal, out ArgumentSyntax? ca);
            if (pa is not null && ca is not null)
            {
                if (!MatchArgument(state, pa, ca))
                {
                    return false;
                }
            }
            else if (pa is not null)
            {
                return false;
            }
            else if (ca is not null && !PassesDefault(state.Model, parameter, ca))
            {
                return false;
            }
        }

        return true;
    }

    private static bool MatchArgument(MatchState state, ArgumentSyntax pat, ArgumentSyntax cand) =>
        cand.RefKindKeyword.IsKind(pat.RefKindKeyword.Kind()) && Match(state, pat.Expression, cand.Expression);

    /// <summary>Parameter ordinal → argument, or null when an argument has no single parameter (e.g. expanded <c>params</c>).</summary>
    private static Dictionary<int, ArgumentSyntax>? ByParameter(IMethodSymbol method, SeparatedSyntaxList<ArgumentSyntax> arguments)
    {
        Dictionary<int, ArgumentSyntax> map = [];
        for (int i = 0; i < arguments.Count; i++)
        {
            ArgumentSyntax argument = arguments[i];
            IParameterSymbol? parameter = argument.NameColon is { } nameColon
                ? method.Parameters.FirstOrDefault(p => p.Name == nameColon.Name.Identifier.ValueText)
                : i < method.Parameters.Length ? method.Parameters[i] : null;
            if (parameter is null || map.ContainsKey(parameter.Ordinal))
            {
                return null;
            }

            map[parameter.Ordinal] = argument;
        }

        return map;
    }

    private static bool PassesDefault(SemanticModel model, IParameterSymbol parameter, ArgumentSyntax argument)
    {
        if (!parameter.HasExplicitDefaultValue)
        {
            return false;
        }

        Optional<object?> value = model.GetConstantValue(argument.Expression);
        return value.HasValue && Equals(value.Value, parameter.ExplicitDefaultValue);
    }

    /// <summary>
    /// <c>[System.Obsolete]</c> (no argument list) matches the attribute with any arguments; with an argument list
    /// (even <c>()</c>) the arguments must match too: positional ones in order, named ones (<c>Prop = x</c>) by name.
    /// </summary>
    private static bool MatchAttribute(MatchState state, AttributeSyntax pat, AttributeSyntax cand)
    {
        if (pat.ArgumentList is { } patArguments)
        {
            SeparatedSyntaxList<AttributeArgumentSyntax> candArguments = cand.ArgumentList?.Arguments ?? default;
            List<AttributeArgumentSyntax> patPositional = [.. patArguments.Arguments.Where(a => a.NameEquals is null)];
            List<AttributeArgumentSyntax> candPositional = [.. candArguments.Where(a => a.NameEquals is null)];
            List<AttributeArgumentSyntax> patNamed = [.. patArguments.Arguments.Where(a => a.NameEquals is not null)];
            List<AttributeArgumentSyntax> candNamed = [.. candArguments.Where(a => a.NameEquals is not null)];
            if (patPositional.Count != candPositional.Count || patNamed.Count != candNamed.Count)
            {
                return false;
            }

            for (int i = 0; i < patPositional.Count; i++)
            {
                if (!Match(state, patPositional[i], candPositional[i]))
                {
                    return false;
                }
            }

            foreach (AttributeArgumentSyntax named in patNamed)
            {
                string name = named.NameEquals!.Name.Identifier.ValueText;
                if (candNamed.FirstOrDefault(c => c.NameEquals!.Name.Identifier.ValueText == name) is not { } match
                    || !Match(state, named.Expression, match.Expression))
                {
                    return false;
                }
            }
        }

        return state.Pair(pat, cand);
    }

    private static bool IsNameOf(InvocationExpressionSyntax invocation) =>
        invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" };

    /// <summary>The <c>a</c> of <c>a?.M()</c> for the member binding <c>.M</c>.</summary>
    internal static ExpressionSyntax? ConditionalReceiver(SyntaxNode binding)
    {
        for (SyntaxNode current = binding; current.Parent is { } parent; current = parent)
        {
            if (parent is ConditionalAccessExpressionSyntax ca)
            {
                return ca.WhenNotNull == current ? ca.Expression : null;
            }
        }

        return null;
    }

    /// <summary>Does the pattern node, with bound code plugged in, mean the same symbol as the candidate node here?</summary>
    private static bool SameMeaning(MatchState state, SyntaxNode pat, SyntaxNode cand, int position, CancellationToken cancellationToken)
    {
        CompiledPattern p = state.Pattern;
        if (ReferencesOuterDeclaredName(p, pat))
        {
            return true; // e.g. x.Name inside a pattern lambda: checked structurally only.
        }

        SemanticModel model = state.Model!;
        ISymbol? candidateSymbol = model.GetSymbolInfo(cand, cancellationToken).Symbol;
        if (candidateSymbol is null)
        {
            return false;
        }

        if (pat is AttributeSyntax attribute)
        {
            ISymbol? ctor = model.GetSpeculativeSymbolInfo(position, Substitute(state, attribute)).Symbol;
            return attribute.ArgumentList is null
                ? SameSymbol(candidateSymbol.ContainingType, ctor?.ContainingType)
                : SameSymbol(candidateSymbol, ctor);
        }

        ExpressionSyntax standalone = Substitute(state, Standalone((ExpressionSyntax)pat));
        SymbolInfo spec = model.GetSpeculativeSymbolInfo(position, standalone, SpeculativeBindingOption.BindAsExpression);
        ISymbol? patternSymbol = spec.Symbol ?? (spec.CandidateSymbols.Length == 1 ? spec.CandidateSymbols[0] : null);
        return SameSymbol(candidateSymbol, patternSymbol)
            // A bare method name in the pattern means the method group: whichever overload the code picked is one of them.
            || (pat is MemberAccessExpressionSyntax or SimpleNameSyntax && spec.CandidateSymbols.Any(s => SameSymbol(candidateSymbol, s)));
    }

    private static bool ReferencesOuterDeclaredName(CompiledPattern p, SyntaxNode node)
    {
        if (p.DeclaredNames.Count == 0)
        {
            return false;
        }

        HashSet<string> declaredInside = new(
            node.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken) && t.Parent is not SimpleNameSyntax).Select(t => t.ValueText),
            StringComparer.Ordinal);
        return node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Any(id => p.DeclaredNames.Contains(id.Identifier.ValueText) && !declaredInside.Contains(id.Identifier.ValueText));
    }

    /// <summary>A pattern node that can be bound on its own: <c>.M()</c> inside <c>$x$?.M()</c> becomes <c>$x$.M()</c>.</summary>
    private static ExpressionSyntax Standalone(ExpressionSyntax node)
    {
        MemberBindingExpressionSyntax? binding = node.DescendantNodesAndSelf().OfType<MemberBindingExpressionSyntax>().FirstOrDefault();
        if (binding is null || ConditionalReceiver(binding) is not { } receiver || !node.Span.Contains(binding.Span) || binding.SpanStart != node.SpanStart)
        {
            return node;
        }

        MemberAccessExpressionSyntax access = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, Standalone(receiver), binding.Name);
        return node == binding ? access : node.ReplaceNode(binding, access);
    }

    /// <summary>The node with each placeholder replaced by the code it bound to.</summary>
    private static T Substitute<T>(MatchState state, T node)
        where T : SyntaxNode
    {
        List<IdentifierNameSyntax> targets = node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Where(state.Pattern.IsPlaceholder).ToList();
        return node.ReplaceNodes(targets, (original, _) =>
            state.Bindings.TryGetValue(original.Identifier.ValueText, out ExpressionSyntax? bound)
                ? (original.Parent is TypeArgumentListSyntax ? bound.WithoutTrivia() : Parenthesize(bound)).WithTriviaFrom(original)
                : original);
    }

    private sealed class MatchState(CompiledPattern pattern, SemanticModel? model)
    {
        public CompiledPattern Pattern { get; } = pattern;

        public SemanticModel? Model { get; } = model;

        public Dictionary<string, ExpressionSyntax> Bindings { get; private set; } = [];

        /// <summary>Pattern-declared name → the candidate's name for it.</summary>
        public Dictionary<string, string> Renames { get; private set; } = new(StringComparer.Ordinal);

        /// <summary>Pattern node → candidate node, for the semantic check.</summary>
        public List<(SyntaxNode Pattern, SyntaxNode Candidate)> Pairs { get; } = [];

        /// <summary>Records a pair for the semantic check (only when there is a model to check with); always true.</summary>
        public bool Pair(SyntaxNode pat, SyntaxNode cand)
        {
            if (Model is not null)
            {
                Pairs.Add((pat, cand));
            }

            return true;
        }

        public Snapshot Save() => new(new Dictionary<string, ExpressionSyntax>(Bindings), new Dictionary<string, string>(Renames, StringComparer.Ordinal), Pairs.Count);

        public void Restore(Snapshot snapshot)
        {
            Bindings = new Dictionary<string, ExpressionSyntax>(snapshot.Bindings);
            Renames = new Dictionary<string, string>(snapshot.Renames, StringComparer.Ordinal);
            Pairs.RemoveRange(snapshot.PairCount, Pairs.Count - snapshot.PairCount);
        }

        public sealed class Snapshot(Dictionary<string, ExpressionSyntax> bindings, Dictionary<string, string> renames, int pairCount)
        {
            public Dictionary<string, ExpressionSyntax> Bindings { get; } = bindings;

            public Dictionary<string, string> Renames { get; } = renames;

            public int PairCount { get; } = pairCount;
        }
    }
}
