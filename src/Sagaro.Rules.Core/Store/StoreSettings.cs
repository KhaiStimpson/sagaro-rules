using System.Text;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Yaml;

namespace Sagaro.Rules.Core.Store;

/// <summary>
/// The user's settings (docs/store.md, "Settings"): <c>~/.sagaro/config.yaml</c>, overridden key by key by
/// <c>~/.sagaro/repos/&lt;key&gt;/config.yaml</c>. Every key has a default, so a missing or empty file is fine.
/// Schema: <c>schema/sagaro-store-config.schema.json</c>.
/// </summary>
public sealed class StoreSettings
{
    public const string SchemaModeline = "# yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-store-config.schema.json";

    /// <summary>Every setting: <c>section.key</c>, its allowed values (the first is the default), and what it does.</summary>
    public static IReadOnlyList<Setting> Known { get; } =
    [
        new("store.enabled", ["true", "false"], "false: no tool reads the store (same as --no-store everywhere)"),
        new("claude.rules", ["mcpOnly", "sessionStart", "off"], "how the active rules reach Claude"),
        new("claude.prePr", ["report", "blockErrors", "blockNew", "off"], "the check before a PR is created"),
        new("claude.postEdit", ["on", "off"], "check each edited .cs file through the running MCP server"),
        new("claude.silencing", ["ask", "off"], "ask before #pragma, NoWarn, .editorconfig none or a baseline silences an SR rule"),
        new("claude.mcp", ["on", "off"], "off: the MCP server offers no tools"),
        new("claude.fromReviews", ["on", "off"], "off: /sagaro-from-reviews stops at once"),
        new("claude.ruleFromCorrection", ["on", "off"], "off: /sagaro-rule stops at once"),
        new("claude.newRuleLayer", ["userRepo", "userProject", "global"], "where Claude writes new rules"),
        new("claude.offerPromote", ["on", "off"], "off: no offer to promote a rule Claude created"),
    ];

    private readonly Dictionary<string, string> _values;

    private StoreSettings(Dictionary<string, string> values, IReadOnlyList<string> problems)
    {
        _values = values;
        Problems = problems;
    }

    /// <summary>Every default.</summary>
    public static StoreSettings Defaults { get; } = new(new Dictionary<string, string>(StringComparer.Ordinal), []);

    /// <summary>Unknown keys and values that aren't allowed (they fall back to the default), as sentences.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Only the keys this file sets (canonical spelling).</summary>
    public IReadOnlyDictionary<string, string> Explicit => _values;

    public bool StoreEnabled => Get("store.enabled") == "true";

    /// <summary><c>sessionStart</c>, <c>mcpOnly</c> or <c>off</c>.</summary>
    public string ClaudeRules => Get("claude.rules");

    /// <summary><c>report</c>, <c>blockErrors</c>, <c>blockNew</c> or <c>off</c>.</summary>
    public string PrePr => Get("claude.prePr");

    public bool PostEdit => Get("claude.postEdit") == "on";

    public bool SilencingAsk => Get("claude.silencing") == "ask";

    public bool Mcp => Get("claude.mcp") == "on";

    public bool FromReviews => Get("claude.fromReviews") == "on";

    public bool RuleFromCorrection => Get("claude.ruleFromCorrection") == "on";

    public RuleLayer NewRuleLayer => RuleLayers.TryParse(Get("claude.newRuleLayer"), out RuleLayer layer) ? layer : RuleLayer.UserRepo;

    public bool OfferPromote => Get("claude.offerPromote") == "on";

    /// <summary>The effective value of <paramref name="key"/> (<c>section.key</c>): this file's, else the default.</summary>
    public string Get(string key)
    {
        Setting setting = Find(key) ?? throw new ArgumentException($"There's no setting '{key}'.", nameof(key));
        return _values.TryGetValue(setting.Key, out string? value) ? value : setting.Default;
    }

    /// <summary>The known setting named <paramref name="key"/> (any case), or null.</summary>
    public static Setting? Find(string key) => Known.FirstOrDefault(s => string.Equals(s.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads a <c>config.yaml</c>. Values are matched case-insensitively; <c>true</c>/<c>false</c> and <c>on</c>/<c>off</c> are interchangeable.</summary>
    public static StoreSettings Parse(string? text)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        List<string> problems = [];
        if (string.IsNullOrWhiteSpace(text))
        {
            return new StoreSettings(values, problems);
        }

        YamlDocument document = YamlReader.Read(text!);
        problems.AddRange(document.Problems.Select(p => p.Message));
        foreach (YamlEntry section in document.Entries)
        {
            if (section.Value.Kind != YamlValueKind.Map)
            {
                problems.Add($"'{section.Key}' should be a section (store: or claude:) with settings under it.");
                continue;
            }

            foreach (YamlEntry entry in section.Value.Entries)
            {
                string key = section.Key + "." + entry.Key;
                if (Find(key) is not { } setting)
                {
                    problems.Add($"'{key}' isn't a setting. Known settings: {string.Join(", ", Known.Select(s => s.Key))}.");
                    continue;
                }

                if (setting.Normalize(entry.Value.Text) is { } value)
                {
                    values[setting.Key] = value;
                }
                else
                {
                    problems.Add($"'{key}: {entry.Value.Text}' isn't allowed; use {string.Join(", ", setting.Values)}. Using the default, {setting.Default}.");
                }
            }
        }

        return new StoreSettings(values, problems);
    }

    /// <summary>The user's settings with a repo's on top, key by key.</summary>
    public static StoreSettings Merge(StoreSettings user, StoreSettings? repo)
    {
        Dictionary<string, string> values = new(user._values, StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in repo?._values ?? [])
        {
            values[pair.Key] = pair.Value;
        }

        return new StoreSettings(values, [.. user.Problems, .. repo?.Problems ?? []]);
    }

    /// <summary>This file's settings with <paramref name="key"/> set (or removed, for null), or the reason it can't be.</summary>
    public (StoreSettings? Settings, string? Error) With(string key, string? value)
    {
        if (Find(key) is not { } setting)
        {
            return (null, $"There's no setting '{key}'. Known settings: {string.Join(", ", Known.Select(s => s.Key))}.");
        }

        Dictionary<string, string> values = new(_values, StringComparer.Ordinal);
        if (value is null)
        {
            values.Remove(setting.Key);
            return (new StoreSettings(values, []), null);
        }

        if (setting.Normalize(value) is not { } normalized)
        {
            return (null, $"'{value}' isn't allowed for {setting.Key}; use {string.Join(", ", setting.Values)}.");
        }

        values[setting.Key] = normalized;
        return (new StoreSettings(values, []), null);
    }

    /// <summary>The file for the keys this instance sets, sorted, each with a comment saying what it does.</summary>
    public string Render()
    {
        StringBuilder sb = new();
        sb.Append(SchemaModeline).Append('\n');
        sb.Append("# Sagaro Rules settings (docs/store.md). Only the keys you change need to be here.\n");
        foreach (IGrouping<string, Setting> section in Known.Where(s => _values.ContainsKey(s.Key)).GroupBy(s => s.Section))
        {
            sb.Append(section.Key).Append(":\n");
            foreach (Setting setting in section)
            {
                string line = $"  {setting.Name}: {_values[setting.Key]}";
                sb.Append(line.PadRight(32)).Append(" # ").Append(string.Join(" | ", setting.Values)).Append(": ").Append(setting.Description).Append('\n');
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// What rewriting <paramref name="text"/> with <see cref="Render"/> loses: comments it doesn't write itself, and
    /// keys or values that aren't settings (<see cref="Problems"/>). Empty when the file round-trips.
    /// </summary>
    public static IReadOnlyList<string> LostOnRewrite(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        StoreSettings parsed = Parse(text);
        HashSet<string> kept = new(CommentsIn(parsed.Render()), StringComparer.Ordinal);
        return [.. parsed.Problems, .. CommentsIn(text!).Where(c => !kept.Contains(c)).Distinct(StringComparer.Ordinal).Select(c => $"the comment '{c}'")];
    }

    private static IEnumerable<string> CommentsIn(string text)
    {
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r').Trim();
            int hash = line.StartsWith("#", StringComparison.Ordinal) ? 0 : line.IndexOf(" #", StringComparison.Ordinal) is int i and >= 0 ? i + 1 : -1;
            if (hash >= 0 && line.Substring(hash).Trim() is { Length: > 1 } comment)
            {
                yield return comment;
            }
        }
    }

    /// <summary>One setting: <c>section.name</c>, its allowed values (the first is the default) and a description.</summary>
    public sealed class Setting(string key, IReadOnlyList<string> values, string description)
    {
        public string Key { get; } = key;

        public string Section => Key.Substring(0, Key.IndexOf('.'));

        public string Name => Key.Substring(Key.IndexOf('.') + 1);

        public IReadOnlyList<string> Values { get; } = values;

        public string Default => Values[0];

        public string Description { get; } = description;

        /// <summary>The allowed value <paramref name="value"/> means (case-insensitive, true/on and false/off interchangeable), or null.</summary>
        public string? Normalize(string? value)
        {
            string v = (value ?? "").Trim();
            string? exact = Values.FirstOrDefault(x => string.Equals(x, v, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                return exact;
            }

            bool? flag = v.ToLowerInvariant() switch
            {
                "true" or "on" or "yes" => true,
                "false" or "off" or "no" => false,
                _ => null,
            };
            if (flag is null)
            {
                return null;
            }

            string[] same = flag.Value ? ["true", "on"] : ["false", "off"];
            return Values.FirstOrDefault(x => same.Contains(x));
        }
    }
}
