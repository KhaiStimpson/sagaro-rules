using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>
/// "Layer leak": a project that uses a namespace from a referenced assembly in only a few of its files, when
/// (a) it's a core layer (<c>*.Domain</c>, ...) and the namespace is infrastructure (EF Core, ASP.NET Core, ...), or
/// (b) its siblings with the same last name segment never use it (package namespaces only, never <c>System.*</c>).
/// </summary>
internal static class LayerLeakDiscovery
{
    public static IEnumerable<Suggestion> Find(IReadOnlyList<DiscoveryProject> projects, DiscoveryOptions options, CancellationToken cancellationToken)
    {
        HashSet<string> sourceAssemblies = new(projects.Select(p => p.Compilation.AssemblyName ?? p.Name), StringComparer.Ordinal);
        List<ProjectUsage> usages = projects.Select(p => Collect(p, sourceAssemblies, cancellationToken)).ToList();
        foreach (ProjectUsage usage in usages)
        {
            List<ProjectUsage> siblings = usages.Where(o => !ReferenceEquals(o, usage) && IsSibling(o.Name, usage.Name)).ToList();
            HashSet<string> suggested = new(StringComparer.Ordinal);
            if (IsCoreLayer(usage.Name, options))
            {
                foreach (string family in options.InfrastructureNamespaces)
                {
                    List<string> files = usage.FilesUsing(family);
                    if (IsFew(files.Count, usage.FileCount, options) && suggested.Add(family))
                    {
                        List<ProjectUsage> clean = siblings.Where(s => s.FilesUsing(family).Count == 0).ToList();
                        yield return Create(usage, family, files, siblings.Count > 0 && clean.Count == siblings.Count ? clean : null, options);
                    }
                }
            }

            if (siblings.Count == 0)
            {
                continue;
            }

            foreach (string root in usage.PackageRoots.OrderBy(r => r, StringComparer.Ordinal))
            {
                if (IsUnder(root, options.SiblingIgnoredNamespaces) || IsUnder(root, options.InfrastructureNamespaces) || suggested.Contains(root))
                {
                    continue;
                }

                List<string> files = usage.FilesUsing(root);
                if (IsFew(files.Count, usage.FileCount, options) && siblings.All(s => s.FilesUsing(root).Count == 0) && suggested.Add(root))
                {
                    yield return Create(usage, root, files, siblings, options);
                }
            }
        }
    }

    private static Suggestion Create(ProjectUsage usage, string ns, List<string> files, List<ProjectUsage>? cleanSiblings, DiscoveryOptions options)
    {
        string title = $"Keep {ns} out of {usage.Name}";
        string fileNames = string.Join(", ", files.Select(SourceLocations.FileName));
        string because = cleanSiblings is { Count: > 0 }
            ? $"and its {(cleanSiblings.Count == 1 ? "sibling" : "siblings")} {Join(cleanSiblings.Select(s => s.Name).ToList())} never {(cleanSiblings.Count == 1 ? "does" : "do")}"
            : $"and a {LastSegment(usage.Name)} project usually stays free of it";
        string explanation = $"{usage.Name} uses {ns} in only {files.Count} of its {usage.FileCount} files ({fileNames}), {because}. Forbid it in {usage.Name}?";

        RuleDraft draft = new()
        {
            Title = title,
            Message = $"{usage.Name} must not use {ns}",
            CreatedFrom = "discovery (layer leak)",
        };
        draft.ForbidNamespaces.Add(ns);
        draft.ScopeProjects.Add(usage.Name);

        IEnumerable<SuggestionLocation> locations = files.SelectMany(f => usage.LocationsIn(f, ns));
        SuggestionEvidence evidence = new(
            files.Count,
            usage.FileCount,
            $"{files.Count} of {usage.FileCount} files use {ns}",
            SourceLocations.Ordered(locations, options.MaxEvidenceLocations));
        return new Suggestion(SuggestionFingerprint.Create(SuggestionKind.LayerLeak, usage.Name, ns), SuggestionKind.LayerLeak, title, explanation, evidence, draft, []);
    }

    private static ProjectUsage Collect(DiscoveryProject project, HashSet<string> sourceAssemblies, CancellationToken cancellationToken)
    {
        ProjectUsage usage = new(project.Name);
        Compilation compilation = project.Compilation;
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            if (SourceLocations.IsGenerated(tree))
            {
                continue;
            }

            usage.FileCount++;
            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (SimpleNameSyntax name in tree.GetRoot(cancellationToken).DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (name.Ancestors().Any(a => a is UsingDirectiveSyntax))
                {
                    continue;
                }

                ISymbol? symbol = model.GetSymbolInfo(name, cancellationToken).Symbol;
                INamedTypeSymbol? type = symbol switch
                {
                    INamedTypeSymbol t => t,
                    IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol => symbol.ContainingType,
                    _ => null,
                };
                if (type?.ContainingAssembly is not { } assembly
                    || SymbolEqualityComparer.Default.Equals(assembly, compilation.Assembly)
                    || type.ContainingNamespace is not { IsGlobalNamespace: false } ns)
                {
                    continue;
                }

                usage.Add(ns.ToDisplayString(), !sourceAssemblies.Contains(assembly.Name), tree.FilePath, SourceLocations.From(name));
            }
        }

        return usage;
    }

    private static bool IsFew(int files, int total, DiscoveryOptions options) =>
        files >= 1 && files <= options.LayerLeakMaxFiles && files <= total * options.LayerLeakMaxFileShare;

    private static bool IsCoreLayer(string name, DiscoveryOptions options) =>
        options.CoreLayerSuffixes.Any(s => string.Equals(LastSegment(name), s, StringComparison.OrdinalIgnoreCase));

    private static bool IsSibling(string a, string b) =>
        a.IndexOf('.') > 0 && b.IndexOf('.') > 0 && string.Equals(LastSegment(a), LastSegment(b), StringComparison.OrdinalIgnoreCase);

    private static string LastSegment(string name) => name.Substring(name.LastIndexOf('.') + 1);

    private static bool IsUnder(string ns, IEnumerable<string> families) => families.Any(f => ProjectUsage.IsUnder(ns, f));

    private static string Join(List<string> names) =>
        names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
}
