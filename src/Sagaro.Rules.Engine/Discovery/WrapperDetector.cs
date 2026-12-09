using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Engine.Discovery;

/// <summary>A source extension method that is just a thin wrapper around another API.</summary>
internal sealed class Wrapper
{
    public Wrapper(IMethodSymbol wrapperMethod, IMethodSymbol wrapped, bool negated, string match, string replace)
    {
        WrapperMethod = wrapperMethod;
        Wrapped = wrapped;
        Negated = negated;
        Match = match;
        Replace = replace;
    }

    public IMethodSymbol WrapperMethod { get; }
    public IMethodSymbol Wrapped { get; }
    public bool Negated { get; }

    /// <summary>Pattern for calls to the wrapped API, e.g. <c>string.IsNullOrWhiteSpace($value:string$)</c>.</summary>
    public string Match { get; }

    /// <summary>Replacement using the wrapper, e.g. <c>$value$.IsBlank()</c>.</summary>
    public string Replace { get; }

    public string WrappedDisplay => (Negated ? "!" : "") + Wrapped.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + "." + Wrapped.Name;
    public string Usings => WrapperMethod.ContainingNamespace.IsGlobalNamespace ? "" : WrapperMethod.ContainingNamespace.ToDisplayString();
}

/// <summary>
/// Discovery heuristic "unused wrapper": an extension method whose body is just a call to some
/// other method with its parameters passed straight through (optionally negated), e.g.
/// <c>public static bool IsBlank(this string? value) => string.IsNullOrWhiteSpace(value);</c>
/// </summary>
internal static class WrapperDetector
{
    public static Wrapper? TryDetect(IMethodSymbol method, Compilation compilation, CancellationToken ct)
    {
        if (!method.IsExtensionMethod || method.DeclaringSyntaxReferences.Length != 1) return null;
        if (method.DeclaringSyntaxReferences[0].GetSyntax(ct) is not MethodDeclarationSyntax decl) return null;

        var body = decl.ExpressionBody?.Expression
            ?? (decl.Body?.Statements.Count == 1 && decl.Body.Statements[0] is ReturnStatementSyntax r ? r.Expression : null);
        if (body is null) return null;

        var negated = false;
        while (body is ParenthesizedExpressionSyntax p) body = p.Expression;
        if (body is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not)
        {
            negated = true;
            body = not.Operand;
        }
        if (body is not InvocationExpressionSyntax call) return null;

        var model = compilation.GetSemanticModel(decl.SyntaxTree);
        if (model.GetSymbolInfo(call, ct).Symbol is not IMethodSymbol wrapped) return null;
        wrapped = wrapped.ReducedFrom ?? wrapped;
        if (SymbolEqualityComparer.Default.Equals(wrapped.OriginalDefinition, method.OriginalDefinition)) return null;

        // Every argument must be one of the wrapper's parameters, each used once.
        var paramNames = method.Parameters.Select(x => x.Name).ToList();
        string Ph(IParameterSymbol ps, bool typed) =>
            "$" + ps.Name + (typed ? ":" + ps.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat).TrimEnd('?') : "") + "$";

        var args = new List<IParameterSymbol>();
        foreach (var a in call.ArgumentList.Arguments)
        {
            if (model.GetSymbolInfo(a.Expression, ct).Symbol is not IParameterSymbol ps || !SymbolEqualityComparer.Default.Equals(ps.ContainingSymbol, method)) return null;
            args.Add(ps);
        }

        string match;
        if (wrapped.IsStatic && !wrapped.IsExtensionMethod)
        {
            var type = wrapped.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
            match = $"{type}.{wrapped.Name}({string.Join(", ", args.Select(a => Ph(a, typed: true)))})";
        }
        else if (call.Expression is MemberAccessExpressionSyntax ma && model.GetSymbolInfo(ma.Expression, ct).Symbol is IParameterSymbol recv)
        {
            args.Insert(0, recv);
            match = $"{Ph(recv, typed: true)}.{wrapped.Name}({string.Join(", ", args.Skip(1).Select(a => Ph(a, typed: false)))})";
        }
        else
        {
            return null;
        }

        if (args.Count != paramNames.Count || args.Select(a => a.Name).Distinct().Count() != args.Count) return null;

        if (negated) match = "!" + match;
        var first = method.Parameters[0];
        var replace = $"{Ph(first, typed: false)}.{method.Name}({string.Join(", ", method.Parameters.Skip(1).Select(x => Ph(x, typed: false)))})";

        return new Wrapper(method, wrapped, negated, match, replace);
    }

    /// <summary>Counts call sites that call the wrapped API directly (outside the wrapper itself).</summary>
    public static int CountDirectCalls(Wrapper wrapper, Compilation compilation, CancellationToken ct)
    {
        var count = 0;
        var wrapperSpan = wrapper.WrapperMethod.DeclaringSyntaxReferences[0];
        foreach (var tree in compilation.SyntaxTrees)
        {
            SemanticModel? model = null;
            foreach (var inv in tree.GetRoot(ct).DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (Matching.CompiledPattern.RightmostName(inv.Expression) != wrapper.Wrapped.Name) continue;
                if (tree == wrapperSpan.SyntaxTree && wrapperSpan.Span.Contains(inv.Span)) continue;
                model ??= compilation.GetSemanticModel(tree);
                if (model.GetSymbolInfo(inv, ct).Symbol is IMethodSymbol m && Matching.Matcher.SameSymbol(m, wrapper.Wrapped))
                {
                    if (wrapper.Negated == (inv.Parent is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression }))
                        count++;
                }
            }
        }
        return count;
    }

    /// <summary>All wrappers in source that wrap the given API.</summary>
    public static IEnumerable<Wrapper> FindWrappersOf(IMethodSymbol wrapped, Compilation compilation, CancellationToken ct)
    {
        foreach (var symbol in compilation.GetSymbolsWithName(n => true, SymbolFilter.Member, ct))
        {
            if (symbol is not IMethodSymbol { IsExtensionMethod: true } m) continue;
            var w = TryDetect(m, compilation, ct);
            if (w is not null && Matching.Matcher.SameSymbol(w.Wrapped, wrapped)) yield return w;
        }
    }
}
