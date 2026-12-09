namespace Sagaro.Rules.Core.Rules;

/// <summary>A "must have" rule (<c>require</c>): every matching class or method carries one of <see cref="AnyAttribute"/>.</summary>
public sealed class RequireSpec
{
    /// <summary><c>class</c> or <c>method</c>.</summary>
    public string On { get; set; } = "";

    public string? DerivesFrom { get; set; }

    public string? WithAttribute { get; set; }

    public IList<string> AnyAttribute { get; } = new List<string>();
}
