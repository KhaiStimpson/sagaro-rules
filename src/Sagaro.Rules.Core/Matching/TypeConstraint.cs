using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sagaro.Rules.Core.Matching;

/// <summary>
/// A placeholder's type (<c>$task:System.Threading.Tasks.Task$</c>) resolved in one compilation. Bound code satisfies it
/// when its type converts to the constraint by identity, reference or boxing conversion (so derived types, implemented
/// interfaces and <c>Task&lt;T&gt;</c> for <c>Task</c> all count). An open generic (<c>Task&lt;&gt;</c>) is satisfied by
/// any construction of it, directly or through a base type or interface.
/// </summary>
internal sealed class TypeConstraint
{
    private static readonly string[] CommonNamespaces =
        ["System", "System.Threading.Tasks", "System.Collections.Generic", "System.Linq", "System.IO", "System.Text", "System.Threading", "System.Net.Http"];

    private static readonly SymbolDisplayFormat FullName = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.None);

    private TypeConstraint(ITypeSymbol type, bool isOpen)
    {
        Type = type;
        IsOpen = isOpen;
    }

    /// <summary>The type, or for an open generic its definition.</summary>
    public ITypeSymbol Type { get; }

    public bool IsOpen { get; }

    /// <summary>
    /// Resolves <paramref name="placeholder"/>'s type by its full name (or keyword) in <paramref name="compilation"/>; null,
    /// with what to tell the rule author in <paramref name="problem"/>, when it doesn't resolve.
    /// </summary>
    public static TypeConstraint? Resolve(Compilation compilation, Placeholder placeholder, out string? problem)
    {
        string text = placeholder.Type ?? "";
        Resolver resolver = new(compilation, text);
        ITypeSymbol? type = resolver.Resolve(SyntaxFactory.ParseTypeName(text), allowOpen: true);
        if (type is not null)
        {
            problem = null;
            return new TypeConstraint(type, resolver.IsOpen);
        }

        problem = $"${placeholder.Name}:{text}$ names a type that doesn't exist here: {resolver.Missing ?? text}. {resolver.Hint ?? HintFor(compilation, text)}";
        return null;
    }

    public bool IsSatisfiedBy(Compilation compilation, ITypeSymbol? actual)
    {
        if (actual is null || actual.TypeKind == TypeKind.Error)
        {
            return false;
        }

        if (IsOpen)
        {
            return Lineage(actual).Any(t => SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, Type));
        }

        if (SymbolEqualityComparer.Default.Equals(actual, Type))
        {
            return true;
        }

        if (compilation is not CSharpCompilation csharp)
        {
            return false;
        }

        Conversion conversion = csharp.ClassifyConversion(actual, Type);
        return conversion.IsIdentity || (conversion.IsImplicit && (conversion.IsReference || conversion.IsBoxing));
    }

    /// <summary>The type, its base types and its interfaces (for a type parameter, those of its constraints).</summary>
    private static IEnumerable<ITypeSymbol> Lineage(ITypeSymbol type)
    {
        if (type is ITypeParameterSymbol parameter)
        {
            foreach (ITypeSymbol constraint in parameter.ConstraintTypes)
            {
                foreach (ITypeSymbol t in Lineage(constraint))
                {
                    yield return t;
                }
            }

            yield break;
        }

        for (ITypeSymbol? t = type; t is not null; t = t.BaseType)
        {
            yield return t;
        }

        foreach (INamedTypeSymbol i in type.AllInterfaces)
        {
            yield return i;
        }
    }

    /// <summary>"Use the full name, e.g. ...", naming a type with the same simple name when there is one.</summary>
    private static string HintFor(Compilation compilation, string text)
    {
        TypeSyntax syntax = SyntaxFactory.ParseTypeName(text);
        SimpleNameSyntax? last = syntax switch
        {
            QualifiedNameSyntax q => q.Right,
            SimpleNameSyntax s => s,
            _ => null,
        };
        string example = "System.Threading.Tasks.Task";
        if (last is not null)
        {
            string name = last.Identifier.ValueText;
            int arity = last is GenericNameSyntax g ? g.TypeArgumentList.Arguments.Count : 0;
            INamedTypeSymbol? candidate = compilation.GetSymbolsWithName(name, SymbolFilter.Type).OfType<INamedTypeSymbol>().FirstOrDefault(t => t.Arity == arity)
                ?? CommonNamespaces.Select(ns => Namespace(compilation, ns)?.GetTypeMembers(name, arity).FirstOrDefault()).FirstOrDefault(t => t is not null);
            if (candidate is not null)
            {
                example = candidate.ToDisplayString(FullName) + (arity == 0 ? "" : "<" + new string(',', arity - 1) + ">");
            }
        }

        return $"Use the full name, e.g. {example}.";
    }

    private static INamespaceSymbol? Namespace(Compilation compilation, string dotted)
    {
        INamespaceSymbol? current = compilation.GlobalNamespace;
        foreach (string part in dotted.Split('.'))
        {
            current = current?.GetNamespaceMembers().FirstOrDefault(n => n.Name == part);
        }

        return current;
    }

    private static SpecialType? Keyword(SyntaxKind kind) => kind switch
    {
        SyntaxKind.BoolKeyword => SpecialType.System_Boolean,
        SyntaxKind.ByteKeyword => SpecialType.System_Byte,
        SyntaxKind.SByteKeyword => SpecialType.System_SByte,
        SyntaxKind.CharKeyword => SpecialType.System_Char,
        SyntaxKind.DecimalKeyword => SpecialType.System_Decimal,
        SyntaxKind.DoubleKeyword => SpecialType.System_Double,
        SyntaxKind.FloatKeyword => SpecialType.System_Single,
        SyntaxKind.IntKeyword => SpecialType.System_Int32,
        SyntaxKind.UIntKeyword => SpecialType.System_UInt32,
        SyntaxKind.LongKeyword => SpecialType.System_Int64,
        SyntaxKind.ULongKeyword => SpecialType.System_UInt64,
        SyntaxKind.ShortKeyword => SpecialType.System_Int16,
        SyntaxKind.UShortKeyword => SpecialType.System_UInt16,
        SyntaxKind.ObjectKeyword => SpecialType.System_Object,
        SyntaxKind.StringKeyword => SpecialType.System_String,
        _ => null,
    };

    private sealed class Resolver(Compilation compilation, string text)
    {
        public bool IsOpen { get; private set; }

        /// <summary>The first part of the type that doesn't resolve.</summary>
        public string? Missing { get; private set; }

        public string? Hint { get; private set; }

        public ITypeSymbol? Resolve(TypeSyntax syntax, bool allowOpen)
        {
            switch (syntax)
            {
                case PredefinedTypeSyntax predefined:
                    return Keyword(predefined.Keyword.Kind()) is { } special ? compilation.GetSpecialType(special) : Fail(syntax);
                case NullableTypeSyntax nullable:
                    ITypeSymbol? element = Resolve(nullable.ElementType, allowOpen: false);
                    return element is { IsValueType: true }
                        ? compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(element)
                        : element;
                case ArrayTypeSyntax array:
                    ITypeSymbol? type = Resolve(array.ElementType, allowOpen: false);
                    foreach (ArrayRankSpecifierSyntax rank in array.RankSpecifiers.Reverse())
                    {
                        type = type is null ? null : compilation.CreateArrayTypeSymbol(type, rank.Rank);
                    }

                    return type;
                case AliasQualifiedNameSyntax { Alias.Identifier.ValueText: "global" } global:
                    return Name(syntax, [global.Name], allowOpen);
                case NameSyntax name when Segments(name) is { } segments:
                    return Name(syntax, segments, allowOpen);
                default:
                    return Fail(syntax);
            }
        }

        private ITypeSymbol? Name(TypeSyntax whole, IReadOnlyList<SimpleNameSyntax> segments, bool allowOpen)
        {
            INamespaceOrTypeSymbol current = compilation.GlobalNamespace;
            for (int i = 0; i < segments.Count; i++)
            {
                SimpleNameSyntax segment = segments[i];
                string name = segment.Identifier.ValueText;
                bool last = i == segments.Count - 1;
                int arity = segment is GenericNameSyntax g ? g.TypeArgumentList.Arguments.Count : 0;
                INamespaceOrTypeSymbol? next = !last && arity == 0 && current is INamespaceSymbol ns
                    ? ns.GetNamespaceMembers().FirstOrDefault(n => n.Name == name)
                    : null;
                next ??= current.GetTypeMembers(name, arity).FirstOrDefault();
                if (next is null)
                {
                    return Fail(whole);
                }

                if (segment is GenericNameSyntax generic)
                {
                    INamedTypeSymbol definition = (INamedTypeSymbol)next;
                    if (generic.IsUnboundGenericName)
                    {
                        if (!last || !allowOpen)
                        {
                            return Fail(whole);
                        }

                        IsOpen = true;
                        return definition;
                    }

                    List<ITypeSymbol> arguments = [];
                    foreach (TypeSyntax argument in generic.TypeArgumentList.Arguments)
                    {
                        if (Resolve(argument, allowOpen: false) is not { } resolved)
                        {
                            string open = text.Substring(0, generic.Identifier.Span.End);
                            Hint ??= $"To match any {open}<...>, write {open}<{new string(',', arity - 1)}>.";
                            return null;
                        }

                        arguments.Add(resolved);
                    }

                    next = definition.Construct([.. arguments]);
                }

                current = next;
            }

            return current as ITypeSymbol ?? Fail(whole);
        }

        private static IReadOnlyList<SimpleNameSyntax>? Segments(NameSyntax name) => name switch
        {
            SimpleNameSyntax simple => [simple],
            QualifiedNameSyntax qualified when Segments(qualified.Left) is { } left => [.. left, qualified.Right],
            _ => null,
        };

        private ITypeSymbol? Fail(SyntaxNode syntax)
        {
            Missing ??= syntax.ToString();
            return null;
        }
    }
}
