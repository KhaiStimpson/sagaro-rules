using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>One place a rule matched: what to report, and (for a replace rule) the code to put there.</summary>
public sealed class RuleFinding
{
    internal RuleFinding(Rule rule, SyntaxNode node, string message, string? replacement, ImmutableArray<string> usings)
    {
        Rule = rule;
        Node = node;
        Message = message;
        Replacement = replacement;
        Usings = usings;
    }

    public Rule Rule { get; }

    public SyntaxNode Node { get; }

    public Location Location => Node.GetLocation();

    /// <summary>The rule's message (or title) with placeholders filled from the matched code.</summary>
    public string Message { get; }

    /// <summary>The message with the rule id and file it came from, as diagnostics show it: <c>... (SR0001, SR0001-x.yaml)</c>.</summary>
    public string DisplayMessage => $"{Message} ({Rule.Id}, {Rule.FileName})";

    /// <summary>The filled <c>replace</c> template; null for a ban rule.</summary>
    public string? Replacement { get; }

    /// <summary>Namespaces the replacement needs (added by <see cref="RuleFixer"/> only where it doesn't already bind).</summary>
    public ImmutableArray<string> Usings { get; }
}
