using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>A source extension method that is just a thin wrapper around another API.</summary>
public sealed class Wrapper
{
    public Wrapper(IMethodSymbol wrapperMethod, IMethodSymbol wrapped, bool negated, string match, string replace, IReadOnlyList<WrappedParameter> parameters)
    {
        WrapperMethod = wrapperMethod;
        Wrapped = wrapped;
        Negated = negated;
        Match = match;
        Replace = replace;
        Parameters = parameters;
    }

    public IMethodSymbol WrapperMethod { get; }

    public IMethodSymbol Wrapped { get; }

    public bool Negated { get; }

    /// <summary>Pattern for calls to the wrapped API, e.g. <c>string.IsNullOrWhiteSpace($value:string$)</c>.</summary>
    public string Match { get; }

    /// <summary>Replacement using the wrapper, e.g. <c>$value$.IsBlank()</c>.</summary>
    public string Replace { get; }

    /// <summary>Which wrapper parameter is passed to which parameter of the wrapped API (an instance receiver has none).</summary>
    public IReadOnlyList<WrappedParameter> Parameters { get; }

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
