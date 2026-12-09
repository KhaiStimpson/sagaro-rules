namespace Sagaro.Rules.Core.Discovery;

/// <summary>Which namespaces of referenced assemblies one project uses, and where.</summary>
internal sealed class ProjectUsage(string name)
{
    private readonly Dictionary<string, Dictionary<string, List<SuggestionLocation>>> _byNamespace = new(StringComparer.Ordinal);

    public string Name { get; } = name;

    /// <summary>Hand-written source files (generated ones aren't counted).</summary>
    public int FileCount { get; set; }

    /// <summary>The first two segments (<c>Newtonsoft.Json</c>) of namespaces that come from packages, not from the solution's own projects.</summary>
    public HashSet<string> PackageRoots { get; } = new(StringComparer.Ordinal);

    /// <summary><paramref name="ns"/> is <paramref name="family"/> or below it.</summary>
    public static bool IsUnder(string ns, string family) =>
        ns == family || (ns.StartsWith(family, StringComparison.Ordinal) && ns.Length > family.Length && ns[family.Length] == '.');

    public void Add(string ns, bool fromPackage, string file, SuggestionLocation location)
    {
        if (!_byNamespace.TryGetValue(ns, out Dictionary<string, List<SuggestionLocation>>? files))
        {
            _byNamespace[ns] = files = new Dictionary<string, List<SuggestionLocation>>(StringComparer.OrdinalIgnoreCase);
        }

        if (!files.TryGetValue(file, out List<SuggestionLocation>? locations))
        {
            files[file] = locations = [];
        }

        locations.Add(location);
        if (fromPackage)
        {
            string[] parts = ns.Split('.');
            PackageRoots.Add(parts.Length == 1 ? parts[0] : parts[0] + "." + parts[1]);
        }
    }

    /// <summary>Files that use <paramref name="family"/> or a namespace below it, in path order.</summary>
    public List<string> FilesUsing(string family) =>
        _byNamespace
            .Where(n => IsUnder(n.Key, family))
            .SelectMany(n => n.Value.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public IEnumerable<SuggestionLocation> LocationsIn(string file, string family) =>
        _byNamespace
            .Where(n => IsUnder(n.Key, family))
            .SelectMany(n => n.Value.TryGetValue(file, out List<SuggestionLocation>? l) ? l : []);
}
