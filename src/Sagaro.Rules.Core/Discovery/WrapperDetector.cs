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
            if (model.GetSymbolInfo(a.Expression, cancellationToken).Symbol is not IParameterSymbol ps || !SymbolEqualityComparer.Default.Equals(ps.ContainingSymbol, method))
            {
                return null;
            }

            args.Add(ps);
        }

        string match;
        if (wrapped.IsStatic && !wrapped.IsExtensionMethod)
        {
            string type = wrapped.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
            match = $"{type}.{wrapped.Name}({string.Join(", ", args.Select(a => Placeholder(a, typed: true)))})";
        }
        else if (call.Expression is MemberAccessExpressionSyntax ma && model.GetSymbolInfo(ma.Expression, cancellationToken).Symbol is IParameterSymbol recv)
        {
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

        return new Wrapper(method, wrapped, negated, match, replace);
    }

    /// <summary>Counts call sites that call the wrapped API directly (outside the wrapper itself).</summary>
    public static int CountDirectCalls(Wrapper wrapper, Compilation compilation, CancellationToken cancellationToken)
    {
        int count = 0;
        SyntaxReference wrapperSpan = wrapper.WrapperMethod.DeclaringSyntaxReferences[0];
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
                    && Matcher.SameSymbol(m, wrapper.Wrapped)
                    && wrapper.Negated == (inv.Parent is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression }))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>All wrappers in source that wrap the given API.</summary>
    public static IEnumerable<Wrapper> FindWrappersOf(IMethodSymbol wrapped, Compilation compilation, CancellationToken cancellationToken)
    {
        foreach (ISymbol symbol in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Member, cancellationToken))
        {
            if (symbol is not IMethodSymbol { IsExtensionMethod: true } m)
            {
                continue;
            }

            Wrapper? w = TryDetect(m, compilation, cancellationToken);
            if (w is not null && Matcher.SameSymbol(w.Wrapped, wrapped))
            {
                yield return w;
            }
        }
    }

    private static string Placeholder(IParameterSymbol parameter, bool typed) =>
        "$" + parameter.Name
            + (typed ? ":" + parameter.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat).TrimEnd('?') : "")
            + "$";
}
