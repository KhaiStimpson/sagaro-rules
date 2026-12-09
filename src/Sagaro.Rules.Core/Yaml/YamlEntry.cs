using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Yaml;

/// <summary><c>key: value</c>, with where the key's line is in the file.</summary>
internal sealed class YamlEntry(string key, TextSpan span, LinePositionSpan lineSpan, YamlValue value)
{
    public string Key { get; } = key;

    public TextSpan Span { get; } = span;

    public LinePositionSpan LineSpan { get; } = lineSpan;

    public YamlValue Value { get; set; } = value;
}
