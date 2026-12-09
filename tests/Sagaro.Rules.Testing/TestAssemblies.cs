using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;

namespace Sagaro.Rules.Testing;

/// <summary>
/// Compiles stand-ins for package assemblies (EF Core, ASP.NET Core, ...) in memory, so a test project can
/// reference them as metadata, exactly like a NuGet package.
/// </summary>
public static class TestAssemblies
{
    /// <summary>System.* and netstandard from the test host: enough for the BCL, LINQ and nullability attributes.</summary>
    public static readonly ImmutableArray<MetadataReference> Framework =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToImmutableArray();

    private static readonly ConcurrentDictionary<string, MetadataReference> Cache = new(StringComparer.Ordinal);

    /// <summary>Compiles <paramref name="code"/> into an assembly called <paramref name="assemblyName"/> (cached by name).</summary>
    public static MetadataReference Compile(string assemblyName, string code) => Cache.GetOrAdd(assemblyName, _ =>
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName,
            [CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.Latest))],
            Framework,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream stream = new();
        Microsoft.CodeAnalysis.Emit.EmitResult result = compilation.Emit(stream);
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty("Fake assembly does not compile");
        return MetadataReference.CreateFromImage(stream.ToArray());
    });

    /// <summary>A stand-in for the EF Core package: <c>DbContext</c>, <c>DbSet&lt;T&gt;</c>, <c>EntityTypeBuilder&lt;T&gt;</c>.</summary>
    public static MetadataReference EntityFrameworkCore => Compile("Microsoft.EntityFrameworkCore", """
        namespace Microsoft.EntityFrameworkCore
        {
            public class DbContext { }
            public class DbSet<T> where T : class { }
            public interface IEntityTypeConfiguration<T> where T : class
            {
                void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> builder);
            }
        }
        namespace Microsoft.EntityFrameworkCore.Metadata.Builders
        {
            public class EntityTypeBuilder<T> where T : class
            {
                public EntityTypeBuilder<T> ToTable(string name) => this;
            }
        }
        """);

    /// <summary>
    /// A stand-in for ASP.NET Core MVC: <c>ControllerBase</c>, <c>Controller</c>, <c>[ApiController]</c>, <c>[HttpGet]</c>,
    /// and <c>[Authorize]</c> / <c>[AllowAnonymous]</c> (inherited, like the real ones).
    /// </summary>
    public static MetadataReference AspNetCore => Compile("Microsoft.AspNetCore.Mvc.Core", """
        namespace Microsoft.AspNetCore.Mvc
        {
            public abstract class ControllerBase { }
            public abstract class Controller : ControllerBase { }
            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class ApiControllerAttribute : System.Attribute { }
            [System.AttributeUsage(System.AttributeTargets.Method)]
            public sealed class HttpGetAttribute : System.Attribute { }
        }
        namespace Microsoft.AspNetCore.Authorization
        {
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
            public class AuthorizeAttribute : System.Attribute
            {
                public AuthorizeAttribute() { }
                public AuthorizeAttribute(string policy) { Policy = policy; }
                public string? Policy { get; set; }
                public string? Roles { get; set; }
            }
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
            public sealed class AllowAnonymousAttribute : System.Attribute { }
        }
        """);

    /// <summary>A stand-in for a JSON package nobody in the domain layer should need.</summary>
    public static MetadataReference NewtonsoftJson => Compile("Newtonsoft.Json", """
        namespace Newtonsoft.Json
        {
            public static class JsonConvert
            {
                public static string SerializeObject(object? value) => "{}";
            }
        }
        """);
}
