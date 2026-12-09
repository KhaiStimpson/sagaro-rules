using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>How rule files name types: <c>Namespace.Outer.Type</c>, without type arguments or <c>global::</c>.</summary>
internal static class SymbolNames
{
    private const string AttributeSuffix = "Attribute";

    public static string FullName(INamedTypeSymbol type)
    {
        string name = type.Name;
        for (INamedTypeSymbol? outer = type.ContainingType; outer is not null; outer = outer.ContainingType)
        {
            name = outer.Name + "." + name;
        }

        return type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + name : name;
    }

    /// <summary><c>Contoso.Base&lt;T&gt;</c> and <c>Contoso.Base`1</c> → <c>Contoso.Base</c>.</summary>
    public static string WithoutTypeArguments(string name)
    {
        string trimmed = name.Trim();
        int cut = trimmed.IndexOfAny(['<', '`']);
        return cut < 0 ? trimmed : trimmed.Substring(0, cut);
    }

    /// <summary>Does the type's full name equal <paramref name="name"/>, with or without the <c>Attribute</c> suffix?</summary>
    public static bool IsAttributeNamed(INamedTypeSymbol type, string name)
    {
        string full = FullName(type);
        string wanted = WithoutTypeArguments(name);
        return full == wanted || full == wanted + AttributeSuffix;
    }

    /// <summary><c>Microsoft.AspNetCore.Authorization.AuthorizeAttribute</c> → <c>Authorize</c>.</summary>
    public static string ShortAttributeName(string name)
    {
        string simple = WithoutTypeArguments(name);
        simple = simple.Substring(simple.LastIndexOf('.') + 1);
        return simple.Length > AttributeSuffix.Length && simple.EndsWith(AttributeSuffix, StringComparison.Ordinal)
            ? simple.Substring(0, simple.Length - AttributeSuffix.Length)
            : simple;
    }

    /// <summary>The namespace part of a full type name (empty for a type in the global namespace).</summary>
    public static string NamespaceOf(string name)
    {
        string simple = WithoutTypeArguments(name);
        int dot = simple.LastIndexOf('.');
        return dot < 0 ? "" : simple.Substring(0, dot);
    }
}
