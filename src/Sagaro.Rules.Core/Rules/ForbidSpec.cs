namespace Sagaro.Rules.Core.Rules;

/// <summary>A layer rule (<c>forbid</c>): no use of types or members in these namespaces (or below).</summary>
public sealed class ForbidSpec
{
    public IList<string> Namespaces { get; } = new List<string>();
}
