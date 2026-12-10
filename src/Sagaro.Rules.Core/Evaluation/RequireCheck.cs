using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>
/// "Must have" rules (<c>require</c>). A class counts its own attributes and those it inherits from base classes
/// (attributes whose <c>[AttributeUsage]</c> says <c>Inherited</c>, the default); a method counts its own, those on
/// the methods it overrides, and those on its class, so <c>[Authorize]</c> on a controller covers its actions.
/// With <c>derivesFrom</c>, abstract classes (and, for <c>on: method</c>, methods of abstract classes) are skipped:
/// their concrete subclasses are checked instead.
/// </summary>
internal static class RequireCheck
{
    public static RuleFinding? Check(CompiledRule compiled, MemberDeclarationSyntax declaration, SemanticModel model, CancellationToken cancellationToken)
    {
        Rule rule = compiled.Rule;
        RequireSpec spec = rule.Require!;
        switch (declaration)
        {
            case ClassDeclarationSyntax cls when spec.On == "class":
                return model.GetDeclaredSymbol(cls, cancellationToken) is INamedTypeSymbol type && IsFirstDeclaration(type, cls) && AppliesToClass(spec, type)
                    && !spec.AnyAttribute.Any(a => HasAttribute(type, a))
                    ? Finding(compiled, cls, cls.Identifier.Span, type.Name)
                    : null;

            case MethodDeclarationSyntax method when spec.On == "method":
                return model.GetDeclaredSymbol(method, cancellationToken) is IMethodSymbol symbol && AppliesToMethod(spec, symbol)
                    && !spec.AnyAttribute.Any(a => HasAttribute(symbol, a) || HasAttribute(symbol.ContainingType, a))
                    ? Finding(compiled, method, method.Identifier.Span, symbol.Name)
                    : null;

            default:
                return null;
        }
    }

    /// <summary>The message when the rule has none: <c>OrdersController has neither [Authorize] nor [AllowAnonymous]. Add one</c>.</summary>
    public static string DefaultMessage(string target, IList<string> attributes)
    {
        List<string> names = [.. attributes.Select(a => "[" + SymbolNames.ShortAttributeName(a) + "]")];
        return names.Count switch
        {
            1 => $"{target} doesn't have {names[0]}. Add it",
            2 => $"{target} has neither {names[0]} nor {names[1]}. Add one",
            _ => $"{target} has none of {string.Join(", ", names.Take(names.Count - 1))} or {names[names.Count - 1]}. Add one",
        };
    }

    /// <summary><c>[Authorize] or [AllowAnonymous]</c>; <c>[A], [B] or [C]</c>.</summary>
    private static string AttributeList(IList<string> attributes)
    {
        List<string> names = [.. attributes.Select(a => "[" + SymbolNames.ShortAttributeName(a) + "]")];
        return names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " or " + names[names.Count - 1];
    }

    private static RuleFinding Finding(CompiledRule compiled, SyntaxNode declaration, Microsoft.CodeAnalysis.Text.TextSpan span, string target)
    {
        Rule rule = compiled.Rule;
        string message = rule.Message is { Length: > 0 } m
            ? MessagePlaceholders.Fill(m, new Dictionary<string, string>(StringComparer.Ordinal) { ["target"] = target, ["attributes"] = AttributeList(rule.Require!.AnyAttribute) })
            : DefaultMessage(target, rule.Require!.AnyAttribute);
        return new RuleFinding(rule, declaration, message, null, ImmutableArray<string>.Empty, span, rule.Require!.AnyAttribute.Select(a => a.Trim()).ToImmutableArray());
    }

    /// <summary>A partial class is reported once, on its first part.</summary>
    private static bool IsFirstDeclaration(INamedTypeSymbol type, ClassDeclarationSyntax declaration) =>
        type.DeclaringSyntaxReferences.FirstOrDefault() is not { } first
        || (first.SyntaxTree == declaration.SyntaxTree && first.Span == declaration.Span);

    private static bool AppliesToClass(RequireSpec spec, INamedTypeSymbol type)
    {
        if (spec.DerivesFrom is { } baseName && (type.IsAbstract || !DerivesFrom(type, baseName)))
        {
            return false;
        }

        return spec.WithAttribute is not { } filter || HasAttribute(type, filter);
    }

    /// <summary>Public, non-static, ordinary methods with a body (no constructors, operators, accessors or local functions).</summary>
    private static bool AppliesToMethod(RequireSpec spec, IMethodSymbol method)
    {
        if (method.MethodKind != MethodKind.Ordinary || method.DeclaredAccessibility != Accessibility.Public || method.IsStatic || method.IsAbstract)
        {
            return false;
        }

        INamedTypeSymbol type = method.ContainingType;
        if (spec.DerivesFrom is { } baseName && (type.IsAbstract || !DerivesFrom(type, baseName)))
        {
            return false;
        }

        return spec.WithAttribute is not { } filter || HasAttribute(method, filter);
    }

    /// <summary>Through every base class (generic bases by their definition) and interface.</summary>
    private static bool DerivesFrom(INamedTypeSymbol type, string baseName)
    {
        string wanted = SymbolNames.WithoutTypeArguments(baseName);
        for (INamedTypeSymbol? b = type.BaseType; b is not null; b = b.BaseType)
        {
            if (SymbolNames.FullName(b.OriginalDefinition) == wanted)
            {
                return true;
            }
        }

        return type.AllInterfaces.Any(i => SymbolNames.FullName(i.OriginalDefinition) == wanted);
    }

    private static bool HasAttribute(INamedTypeSymbol type, string name)
    {
        for (INamedTypeSymbol? t = type; t is not null; t = t.BaseType)
        {
            if (t.GetAttributes().Any(a => IsOrDerivesFrom(a.AttributeClass, name) && (SymbolEqualityComparer.Default.Equals(t, type) || IsInherited(a.AttributeClass!))))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasAttribute(IMethodSymbol method, string name)
    {
        for (IMethodSymbol? m = method; m is not null; m = m.OverriddenMethod)
        {
            if (m.GetAttributes().Any(a => IsOrDerivesFrom(a.AttributeClass, name) && (SymbolEqualityComparer.Default.Equals(m, method) || IsInherited(a.AttributeClass!))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>An attribute class counts when it is the named one or derives from it (a custom <c>[Admin]</c> : <c>AuthorizeAttribute</c>).</summary>
    private static bool IsOrDerivesFrom(INamedTypeSymbol? attributeClass, string name)
    {
        for (INamedTypeSymbol? c = attributeClass; c is not null; c = c.BaseType)
        {
            if (SymbolNames.IsAttributeNamed(c, name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><c>[AttributeUsage(Inherited = ...)]</c>, true when not said (the C# default).</summary>
    private static bool IsInherited(INamedTypeSymbol attributeClass)
    {
        for (INamedTypeSymbol? c = attributeClass; c is not null; c = c.BaseType)
        {
            AttributeData? usage = c.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "System.AttributeUsageAttribute");
            if (usage is not null)
            {
                KeyValuePair<string, TypedConstant> inherited = usage.NamedArguments.FirstOrDefault(n => n.Key == "Inherited");
                return inherited.Key is null || inherited.Value.Value is not false;
            }
        }

        return true;
    }
}
