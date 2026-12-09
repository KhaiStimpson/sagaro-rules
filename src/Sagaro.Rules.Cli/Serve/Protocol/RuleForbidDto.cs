namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>forbid (layer) rules.</summary>
internal sealed class RuleForbidDto
{
    public List<string> Namespaces { get; set; } = [];
}
