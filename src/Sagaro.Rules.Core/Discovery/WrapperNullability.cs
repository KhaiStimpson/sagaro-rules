using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>
/// Compares a wrapper's nullable-flow attributes with the wrapped API's (design §15: the prototype's <c>IsBlank()</c>
/// lacked <c>[NotNullWhen(false)]</c>, so rewriting <c>string.IsNullOrWhiteSpace</c> calls to it produced CS8604).
/// </summary>
public static class WrapperNullability
{
    private const string AttributeNamespace = "System.Diagnostics.CodeAnalysis";

    private static readonly HashSet<string> ParameterAttributes = new(StringComparer.Ordinal)
    {
        "AllowNullAttribute",
        "DisallowNullAttribute",
        "MaybeNullAttribute",
        "NotNullAttribute",
        "MaybeNullWhenAttribute",
        "NotNullWhenAttribute",
        "NotNullIfNotNullAttribute",
        "DoesNotReturnIfAttribute",
    };

    private static readonly HashSet<string> ReturnAttributes = new(StringComparer.Ordinal)
    {
        "MaybeNullAttribute",
        "NotNullAttribute",
        "NotNullIfNotNullAttribute",
    };

    /// <summary>The attributes to copy onto the wrapper, in parameter order, then the return value.</summary>
    public static IReadOnlyList<NullabilityGap> FindGaps(Wrapper wrapper)
    {
        List<NullabilityGap> gaps = [];
        string wrapperName = wrapper.WrapperMethod.Name;
        foreach (WrappedParameter p in wrapper.Parameters)
        {
            foreach (AttributeData attribute in p.Parameter.GetAttributes())
            {
                if (IsFlowAttribute(attribute, ParameterAttributes, out string name)
                    && !Has(p.WrapperParameter.GetAttributes(), name)
                    && Render(attribute, name, wrapper, target: null) is { } text)
                {
                    gaps.Add(new NullabilityGap(wrapperName, p.WrapperParameter.Name, ShortName(name), text));
                }
            }
        }

        if (!wrapper.Negated)
        {
            foreach (AttributeData attribute in wrapper.Wrapped.GetReturnTypeAttributes())
            {
                if (IsFlowAttribute(attribute, ReturnAttributes, out string name)
                    && !Has(wrapper.WrapperMethod.GetReturnTypeAttributes(), name)
                    && Render(attribute, name, wrapper, target: "return") is { } text)
                {
                    gaps.Add(new NullabilityGap(wrapperName, null, ShortName(name), text));
                }
            }
        }

        return gaps;
    }

    private static bool IsFlowAttribute(AttributeData attribute, HashSet<string> names, out string name)
    {
        name = attribute.AttributeClass?.Name ?? "";
        return names.Contains(name) && attribute.AttributeClass!.ContainingNamespace?.ToDisplayString() == AttributeNamespace;
    }

    private static bool Has(IEnumerable<AttributeData> attributes, string name) => attributes.Any(a => a.AttributeClass?.Name == name);

    private static string ShortName(string name) => name.Substring(0, name.Length - "Attribute".Length);

    /// <summary>
    /// <c>[NotNullWhen(false)]</c>; the bool is flipped for a negated wrapper (its return is the API's, inverted), and a
    /// <c>NotNullIfNotNull</c> parameter name is mapped to the wrapper's own parameter. Null when it can't be mapped.
    /// </summary>
    private static string? Render(AttributeData attribute, string name, Wrapper wrapper, string? target)
    {
        List<string> args = [];
        foreach (TypedConstant arg in attribute.ConstructorArguments)
        {
            if (arg.Kind == TypedConstantKind.Primitive && arg.Value is bool b)
            {
                bool flip = wrapper.Negated && name is "NotNullWhenAttribute" or "MaybeNullWhenAttribute";
                args.Add(b != flip ? "true" : "false");
            }
            else if (arg.Kind == TypedConstantKind.Primitive && arg.Value is string parameterName && name == "NotNullIfNotNullAttribute")
            {
                WrappedParameter? mapped = wrapper.Parameters.FirstOrDefault(p => p.Parameter.Name == parameterName);
                if (mapped is null)
                {
                    return null;
                }

                args.Add("\"" + mapped.WrapperParameter.Name + "\"");
            }
            else
            {
                args.Add(arg.ToCSharpString());
            }
        }

        string body = ShortName(name) + (args.Count == 0 ? "" : "(" + string.Join(", ", args) + ")");
        return "[" + (target is null ? "" : target + ": ") + body + "]";
    }
}
