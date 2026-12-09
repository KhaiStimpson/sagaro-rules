namespace Sagaro.Rules.Core.Yaml;

/// <summary>A value in the rule-file YAML subset: nothing, a scalar, a list of scalars, or a map (one level).</summary>
internal sealed class YamlValue
{
    private YamlValue(YamlValueKind kind, string? text, IReadOnlyList<string> items, IReadOnlyList<YamlEntry> entries)
    {
        Kind = kind;
        Text = text;
        Items = items;
        Entries = entries;
    }

    public static YamlValue Empty { get; } = new(YamlValueKind.Empty, null, [], []);

    public YamlValueKind Kind { get; }

    public string? Text { get; }

    public IReadOnlyList<string> Items { get; }

    public IReadOnlyList<YamlEntry> Entries { get; }

    public static YamlValue Scalar(string text) => new(YamlValueKind.Scalar, text, [], []);

    public static YamlValue List(IReadOnlyList<string> items) => new(YamlValueKind.List, null, items, []);

    public static YamlValue Map(IReadOnlyList<YamlEntry> entries) => new(YamlValueKind.Map, null, [], entries);
}
