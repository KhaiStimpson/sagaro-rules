namespace Sagaro.Rules.Core.Yaml;

internal sealed class YamlDocument(IReadOnlyList<YamlEntry> entries, IReadOnlyList<YamlProblem> problems)
{
    public IReadOnlyList<YamlEntry> Entries { get; } = entries;

    public IReadOnlyList<YamlProblem> Problems { get; } = problems;
}
