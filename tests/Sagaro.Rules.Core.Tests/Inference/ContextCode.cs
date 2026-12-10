using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Core.Tests.Inference;

/// <summary>
/// A compiled C# file for semantic tests: <see cref="Default"/> declares the types the inference cases use
/// (Customer, IClock, IHttpClientFactory, an IsBlank() wrapper) and a method body with a <c>/*here*/</c> marker.
/// </summary>
internal sealed class ContextCode
{
    public const string Marker = "/*here*/";

    private const string Default = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Net.Http;

        namespace Contoso.Extensions
        {
            public static class StringExtensions
            {
                public static bool IsBlank(this string? value) => string.IsNullOrWhiteSpace(value);
            }
        }

        namespace Contoso
        {
            public interface IClock { DateTime Now { get; } }
            public interface IHttpClientFactory { HttpClient CreateClient(); }
            public sealed class Customer
            {
                public string Name { get; set; } = "";
                public void Rename(string name) => Name = name;
            }
            public class Animal { }
            public static class Vet
            {
                public static void Treat(Animal animal) { }
                public static void Heal(Animal animal) { }
            }
            public static class Api
            {
                public static int Foo(int first, int second) => first - second;
                public static int Bar(int second, int first) => first - second;
            }
            public sealed class Code
            {
                public void Run(Customer customer, IClock clock, IHttpClientFactory httpClientFactory, List<int> items, object x, int a, int b, Animal pet)
                {
                    /*here*/
                }
            }
        }
        """;

    private static readonly ImmutableArray<MetadataReference> References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToImmutableArray();

    private ContextCode(SyntaxTree tree, SemanticModel model, int position)
    {
        Tree = tree;
        Model = model;
        Position = position;
    }

    public SyntaxTree Tree { get; }

    public SemanticModel Model { get; }

    /// <summary>Where the marker was (inside the method body).</summary>
    public int Position { get; }

    public InferenceContext Context => new(Model, Position);

    /// <summary>The default file with <paramref name="body"/> put where the marker is.</summary>
    public static ContextCode Create(string body = "")
    {
        string source = Default.Replace(Marker, Marker + body, StringComparison.Ordinal);
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest));
        CSharpCompilation compilation = CSharpCompilation.Create(
            "Context",
            [tree],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        return new ContextCode(tree, compilation.GetSemanticModel(tree), source.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length);
    }

    /// <summary>The first node of type <typeparamref name="T"/> whose text is <paramref name="code"/>.</summary>
    public T Find<T>(string code)
        where T : SyntaxNode =>
        Tree.GetRoot().DescendantNodes().OfType<T>().First(n => n.ToString() == code);
}
