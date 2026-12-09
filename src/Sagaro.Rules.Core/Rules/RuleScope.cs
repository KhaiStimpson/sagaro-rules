namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// A rule's <c>scope</c>. File globs are relative to the folder that holds the rule's <c>.sagaro/</c> folder;
/// <see cref="Projects"/> are assembly-name globs.
/// </summary>
public sealed class RuleScope
{
    public IList<string> Include { get; } = new List<string>();

    public IList<string> Exclude { get; } = new List<string>();

    public IList<string> Projects { get; } = new List<string>();

    public bool IsEmpty => Include.Count == 0 && Exclude.Count == 0 && Projects.Count == 0;
}
