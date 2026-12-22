using System.Security.Cryptography;
using System.Text;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>
/// Parsed and compiled rule sets, keyed by a hash of the rule files' paths and texts. The analyzer asks for its
/// rules at every compilation start (every keystroke in the IDE), so unchanged rule files cost one hash.
/// Thread-safe and bounded: the least recently used set is dropped past <see cref="Capacity"/>.
/// </summary>
public static class CompiledRuleSetCache
{
    public const int Capacity = 32;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, LinkedListNode<(string Key, CompiledRuleSet Set)>> Entries = new(StringComparer.Ordinal);
    private static readonly LinkedList<(string Key, CompiledRuleSet Set)> Recency = new();

    /// <summary>The compiled set for these rule files, from the cache when the same files were seen before.</summary>
    public static CompiledRuleSet GetOrCreate(IEnumerable<RuleFile> files)
    {
        List<RuleFile> list = [.. files];
        string key = KeyOf(list);
        lock (Gate)
        {
            if (Entries.TryGetValue(key, out LinkedListNode<(string Key, CompiledRuleSet Set)>? hit))
            {
                Recency.Remove(hit);
                Recency.AddFirst(hit);
                return hit.Value.Set;
            }
        }

        CompiledRuleSet created = CompiledRuleSet.Create(list);
        lock (Gate)
        {
            if (Entries.TryGetValue(key, out LinkedListNode<(string Key, CompiledRuleSet Set)>? raced))
            {
                return raced.Value.Set;
            }

            Entries[key] = Recency.AddFirst((key, created));
            while (Recency.Count > Capacity)
            {
                Entries.Remove(Recency.Last!.Value.Key);
                Recency.RemoveLast();
            }

            return created;
        }
    }

    /// <summary>SHA-256 over every (path, text) pair, independent of file order.</summary>
    internal static string KeyOf(IEnumerable<RuleFile> files)
    {
        StringBuilder all = new();
        foreach (RuleFile file in files.OrderBy(f => f.Path, StringComparer.Ordinal).ThenBy(f => f.Text, StringComparer.Ordinal))
        {
            all.Append(file.Path.Length).Append(':').Append(file.Path).Append(file.Text.Length).Append(':').Append(file.Text);
            all.Append('|').Append(file.Layer is { } layer ? (int)layer : -1).Append('|').Append(file.BaseDirectory).Append('|').Append(file.Pack).Append('|');
        }

        using SHA256 sha = SHA256.Create();
        return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(all.ToString())));
    }
}
