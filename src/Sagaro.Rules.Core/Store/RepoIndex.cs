using System.Text;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Yaml;

namespace Sagaro.Rules.Core.Store;

/// <summary>
/// <c>~/.sagaro/repos.yaml</c>: the repos the store knows, by key, with a friendly name and the clone paths seen
/// (schema: <c>schema/sagaro-repos.schema.json</c>). The tools keep it up to date; it is only an index, so a missing
/// or broken file loses nothing but names and paths.
/// </summary>
public sealed class RepoIndex
{
    public const string SchemaModeline = "# yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-repos.schema.json";

    private readonly SortedDictionary<string, Entry> _entries;

    private RepoIndex(SortedDictionary<string, Entry> entries)
    {
        _entries = entries;
    }

    public IReadOnlyCollection<Entry> Entries => _entries.Values;

    public static RepoIndex Parse(string? text)
    {
        SortedDictionary<string, Entry> entries = new(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(text))
        {
            foreach (YamlEntry repo in YamlReader.Read(text!).Entries.Where(e => e.Value.Kind == YamlValueKind.Map && RepoKey.IsValid(e.Key)))
            {
                string name = repo.Value.Entries.FirstOrDefault(e => e.Key == "name")?.Value.Text ?? RepoKey.NameOf(repo.Key);
                IReadOnlyList<string> paths = repo.Value.Entries.FirstOrDefault(e => e.Key == "paths")?.Value.Items ?? [];
                entries[repo.Key] = new Entry(repo.Key, name, [.. paths]);
            }
        }

        return new RepoIndex(entries);
    }

    public Entry? Find(string key) => _entries.TryGetValue(key, out Entry? entry) ? entry : null;

    /// <summary>Records <paramref name="path"/> as a clone of <paramref name="key"/>; false when it was already there.</summary>
    public bool Record(string key, string path)
    {
        string normalized = path.Replace('\\', '/').TrimEnd('/');
        if (!_entries.TryGetValue(key, out Entry? entry))
        {
            _entries[key] = new Entry(key, RepoKey.NameOf(key), [normalized]);
            return true;
        }

        if (entry.Paths.Any(p => string.Equals(p, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        _entries[key] = new Entry(key, entry.Name, [.. entry.Paths, normalized]);
        return true;
    }

    public string Render()
    {
        StringBuilder sb = new();
        sb.Append(SchemaModeline).Append('\n');
        sb.Append("# The repos your Sagaro Rules store knows (docs/store.md). Kept up to date by the tools.\n");
        foreach (Entry entry in _entries.Values)
        {
            sb.Append(entry.Key).Append(":\n");
            sb.Append("  name: ").Append(RuleParser.Quote(entry.Name)).Append('\n');
            sb.Append("  paths: [").Append(string.Join(", ", entry.Paths.Select(RuleParser.Quote))).Append("]\n");
        }

        return sb.ToString();
    }

    /// <summary>One repo: its key, a friendly name and the clone paths seen (forward slashes).</summary>
    public sealed class Entry(string key, string name, IReadOnlyList<string> paths)
    {
        public string Key { get; } = key;

        public string Name { get; } = name;

        public IReadOnlyList<string> Paths { get; } = paths;
    }
}
