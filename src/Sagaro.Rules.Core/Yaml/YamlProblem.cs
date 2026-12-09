using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Yaml;

internal sealed class YamlProblem(string message, TextSpan span, LinePositionSpan lineSpan)
{
    public string Message { get; } = message;

    public TextSpan Span { get; } = span;

    public LinePositionSpan LineSpan { get; } = lineSpan;
}
