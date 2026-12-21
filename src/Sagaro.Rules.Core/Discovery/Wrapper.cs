using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>A source extension method that is just a thin wrapper around another API.</summary>
public sealed class Wrapper(IMethodSymbol wrapperMethod, IMethodSymbol wrapped, bool negated, string match, string replace, IReadOnlyList<WrappedParameter> parameters)
{
    public IMethodSymbol WrapperMethod { get; } = wrapperMethod;

    public IMethodSymbol Wrapped { get; } = wrapped;

    public bool Negated { get; } = negated;

    /// <summary>Pattern for calls to the wrapped API, e.g. <c>string.IsNullOrWhiteSpace($value:string$)</c>.</summary>
    public string Match { get; } = match;

    /// <summary>Replacement using the wrapper, e.g. <c>$value$.IsBlank()</c>.</summary>
    public string Replace { get; } = replace;

    /// <summary>Which wrapper parameter is passed to which parameter of the wrapped API (an instance receiver has none).</summary>
    public IReadOnlyList<WrappedParameter> Parameters { get; } = parameters;

    public string WrappedDisplay => (Negated ? "!" : "") + Wrapped.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + "." + Wrapped.Name;

    public string Usings => WrapperMethod.ContainingNamespace.IsGlobalNamespace ? "" : WrapperMethod.ContainingNamespace.ToDisplayString();

    /// <summary>The rule that replaces calls to the wrapped API with the wrapper.</summary>
    public RuleDraft ToDraft(string createdFrom)
    {
        RuleDraft draft = new()
        {
            Title = $"Use {WrapperMethod.Name}() instead of {WrappedDisplay}",
            Message = $"Use {Replace} instead of {WrappedDisplay}",
            Match = Match,
            Replace = Replace,
            CreatedFrom = createdFrom,
        };
        if (Usings.Length > 0)
        {
            draft.Usings.Add(Usings);
        }

        return draft;
    }
}
