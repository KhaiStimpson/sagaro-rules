using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Testing;

/// <summary>The framework assemblies test code compiles against (the running runtime's System.* and netstandard).</summary>
public static class TestReferences
{
    public static ImmutableArray<MetadataReference> Framework { get; } =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(System.IO.Path.PathSeparator)
            .Where(p => System.IO.Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || System.IO.Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToImmutableArray();
}
