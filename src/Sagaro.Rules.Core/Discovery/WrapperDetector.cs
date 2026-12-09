using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Matching;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>
/// Discovery heuristic "unused wrapper": an extension method whose body is just a call to some
/// other method with its parameters passed straight through (optionally negated), e.g.
/// <c>public static bool IsBlank(this string? value) => string.IsNullOrWhiteSpace(value);</c>
/// </summary>
public static class WrapperDetector
{
    public static Wrapper? TryDetect(IMethodSymbol method, Compilation compilation, CancellationToken cancellationToken)
    {
        if (!method.IsExtensionMethod || method.DeclaringSyntaxReferences.Length != 1)
        {
            return null;
        }

        if (method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) is not MethodDeclarationSyntax decl)
        {
            return null;
        }

        ExpressionSyntax? body = decl.ExpressionBody?.Expression
            ?? (decl.Body?.Statements.Count == 1 && decl.Body.Statements[0] is ReturnStatementSyntax r ? r.Expression : null);
        if (body is null)
        {
            return null;
        }

        bool negated = false;
        while (body is ParenthesizedExpressionSyntax p)
        {
            body = p.Expression;
        }

        if (body is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not)
        {
            negated = true;
            body = not.Operand;
        }

        if (body is not InvocationExpressionSyntax call)
        {
            return null;
        }

        SemanticModel model = compilation.GetSemanticModel(decl.SyntaxTree);
        if (model.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol wrapped)
        {
            return null;
        }

        wrapped = wrapped.ReducedFrom ?? wrapped;
        if (SymbolEqualityComparer.Default.Equals(wrapped.OriginalDefinition, method.OriginalDefinition))
        {
            return null;
        }

        // Every argument must be one of the wrapper's parameters, each used once.
        List<string> paramNames = method.Parameters.Select(x => x.Name).ToList();

        List<IParameterSymbol> args = [];
        foreach (ArgumentSyntax a in call.ArgumentList.Arguments)
        {
            if (OwnParameter(a.Expression) is not { } ps)
            {
                return null;
            }

            args.Add(ps);
        }

        string match;
        List<WrappedParameter> map = [];
        if (wrapped.IsStatic && !wrapped.IsExtensionMethod)
        {
            string type = wrapped.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
            match = $"{type}.{wrapped.Name}({string.Join(", ", args.Select(a => Placeholder(a, typed: true)))})";
            MapArguments(call.ArgumentList, args, wrapped, offset: 0, map);
        }
        else if (call.Expression is MemberAccessExpressionSyntax ma && OwnParameter(ma.Expression) is { } recv)
        {
            MapArguments(call.ArgumentList, args, wrapped, offset: wrapped.IsExtensionMethod ? 1 : 0, map);
            if (wrapped.IsExtensionMethod && wrapped.Parameters.Length > 0)
            {
                map.Insert(0, new WrappedParameter(recv, wrapped.Parameters[0]));
            }

            args.Insert(0, recv);
            match = $"{Placeholder(recv, typed: true)}.{wrapped.Name}({string.Join(", ", args.Skip(1).Select(a => Placeholder(a, typed: false)))})";
        }
        else
        {
            return null;
        }

        if (args.Count != paramNames.Count || args.Select(a => a.Name).Distinct().Count() != args.Count)
        {
            return null;
        }

        if (negated)
        {
            match = "!" + match;
        }

        IParameterSymbol first = method.Parameters[0];
        string replace = $"{Placeholder(first, typed: false)}.{method.Name}({string.Join(", ", method.Parameters.Skip(1).Select(x => Placeholder(x, typed: false)))})";

        return new Wrapper(method, wrapped, negated, match, replace, map);

        IParameterSymbol? OwnParameter(ExpressionSyntax expression) =>
            model.GetSymbolInfo(expression, cancellationToken).Symbol is IParameterSymbol ps && SymbolEqualityComparer.Default.Equals(ps.ContainingSymbol, method)
                ? ps
                : null;
    }

    /// <summary>Counts call sites that call the wrapped API directly (outside the wrapper itself).</summary>
    public static int CountDirectCalls(Wrapper wrapper, Compilation compilation, CancellationToken cancellationToken) =>
        FindDirectCalls(wrapper, compilation, cancellationToken).Count;

    /// <summary>
    /// Call sites in <paramref name="compilation"/> that call the wrapped API directly (outside the wrapper itself).
    /// The compilation may be another project than the wrapper's: the API is compared by its documentation id.
    /// </summary>
    public static IReadOnlyList<InvocationExpressionSyntax> FindDirectCalls(Wrapper wrapper, Compilation compilation, CancellationToken cancellationToken)
    {
        List<InvocationExpressionSyntax> calls = [];
        SyntaxReference wrapperSpan = wrapper.WrapperMethod.DeclaringSyntaxReferences[0];
        string? wrappedKey = SymbolKey(wrapper.Wrapped);
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            SemanticModel? model = null;
            foreach (InvocationExpressionSyntax inv in tree.GetRoot(cancellationToken).DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (CompiledPattern.RightmostName(inv.Expression) != wrapper.Wrapped.Name)
                {
                    continue;
                }

                if (tree == wrapperSpan.SyntaxTree && wrapperSpan.Span.Contains(inv.Span))
                {
                    continue;
                }

                model ??= compilation.GetSemanticModel(tree);
                if (model.GetSymbolInfo(inv, cancellationToken).Symbol is IMethodSymbol m
                    && (Matcher.SameSymbol(m, wrapper.Wrapped) || (wrappedKey is not null && SymbolKey(m) == wrappedKey))
                    && wrapper.Negated == (inv.Parent is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression }))
                {
                    calls.Add(inv);
                }
            }
        }

        return calls;
    }

    /// <summary>All wrappers in source that wrap the given API.</summary>
    public static IEnumerable<Wrapper> FindWrappersOf(IMethodSymbol wrapped, Compilation compilation, CancellationToken cancellationToken)
    {
        foreach (Wrapper w in FindWrappers(compilation, cancellationToken))
        {
            if (Matcher.SameSymbol(w.Wrapped, wrapped))
            {
                yield return w;
            }
        }
    }

    /// <summary>Every wrapper declared in <paramref name="compilation"/>'s source.</summary>
    public static IEnumerable<Wrapper> FindWrappers(Compilation compilation, CancellationToken cancellationToken)
    {
        foreach (ISymbol symbol in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Member, cancellationToken))
        {
            if (symbol is not IMethodSymbol { IsExtensionMethod: true } m)
            {
                continue;
            }

            Wrapper? w = TryDetect(m, compilation, cancellationToken);
            if (w is not null)
            {
                yield return w;
            }
        }
    }

    /// <summary>
    /// Identifies a symbol across compilations by its documentation id. Not by assembly: <c>string</c> lives in
    /// System.Runtime, netstandard or System.Private.CoreLib depending on the project's references.
    /// </summary>
    internal static string? SymbolKey(ISymbol symbol)
    {
        ISymbol s = symbol is IMethodSymbol m ? (m.ReducedFrom ?? m).OriginalDefinition : symbol.OriginalDefinition;
        return s.GetDocumentationCommentId();
    }

    private static void MapArguments(ArgumentListSyntax list, List<IParameterSymbol> args, IMethodSymbol wrapped, int offset, List<WrappedParameter> map)
    {
        for (int i = 0; i < args.Count; i++)
        {
            ArgumentSyntax argument = list.Arguments[i];
            IParameterSymbol? target = argument.NameColon is { } nameColon
                ? wrapped.Parameters.FirstOrDefault(p => p.Name == nameColon.Name.Identifier.ValueText)
                : i + offset < wrapped.Parameters.Length && !wrapped.Parameters[i + offset].IsParams ? wrapped.Parameters[i + offset] : null;
            if (target is not null)
            {
                map.Add(new WrappedParameter(args[i], target));
            }
        }
    }

    private static string Placeholder(IParameterSymbol parameter, bool typed) =>
        "$" + parameter.Name
            + (typed ? ":" + parameter.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat).TrimEnd('?') : "")
            + "$";
}
