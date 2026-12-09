namespace Sagaro.Rules.Package.Tests.Infrastructure;

/// <summary>
/// What a Roslyn 4.8 host (VS 2022 17.8, the .NET 8 SDK compiler, C# Dev Kit of that era) provides to analyzers:
/// the compiler and workspace assemblies, and the netstandard2.0 dependencies of the Microsoft.CodeAnalysis.Common /
/// Workspaces.Common 4.8.0 packages, each at the highest assembly version those packages ship. An analyzer that
/// references anything newer, or anything else, may fail to load there (CS8032 / CS9057).
/// </summary>
internal static class Roslyn48Host
{
    public static readonly Version MaxRoslyn = new(4, 8, 0, 0);

    public static readonly IReadOnlyDictionary<string, Version> Provided = new Dictionary<string, Version>(StringComparer.Ordinal)
    {
        ["netstandard"] = new(2, 0, 0, 0),
        ["Microsoft.CodeAnalysis"] = MaxRoslyn,
        ["Microsoft.CodeAnalysis.CSharp"] = MaxRoslyn,
        ["Microsoft.CodeAnalysis.Workspaces"] = MaxRoslyn,
        ["Microsoft.CodeAnalysis.CSharp.Workspaces"] = MaxRoslyn,
        ["System.Collections.Immutable"] = new(7, 0, 0, 0),
        ["System.Reflection.Metadata"] = new(7, 0, 0, 0),
        ["System.Text.Encoding.CodePages"] = new(7, 0, 0, 0),
        ["System.Memory"] = new(4, 0, 1, 2),
        ["System.Buffers"] = new(4, 0, 3, 0),
        ["System.Numerics.Vectors"] = new(4, 1, 4, 0),
        ["System.Runtime.CompilerServices.Unsafe"] = new(6, 0, 0, 0),
        ["System.Threading.Tasks.Extensions"] = new(4, 2, 0, 1),
        ["System.Composition.AttributedModel"] = new(7, 0, 0, 0),
        ["System.Composition.Convention"] = new(7, 0, 0, 0),
        ["System.Composition.Hosting"] = new(7, 0, 0, 0),
        ["System.Composition.Runtime"] = new(7, 0, 0, 0),
        ["System.Composition.TypedParts"] = new(7, 0, 0, 0),
        ["Microsoft.Bcl.AsyncInterfaces"] = new(7, 0, 0, 0),
        ["System.IO.Pipelines"] = new(7, 0, 0, 0),
        ["System.Threading.Channels"] = new(7, 0, 0, 0),
    };
}
