using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Evaluation;

/// <summary>One place a rule matched: what to report, and (for a replace rule) the code to put there.</summary>
public sealed class RuleFinding
{
    internal RuleFinding(Rule rule, SyntaxNode node, string message, string? replacement, ImmutableArray<string> usings)
        : this(rule, node, message, replacement, usings, node.Span, ImmutableArray<string>.Empty)
    {
    }

    internal RuleFinding(Rule rule, SyntaxNode node, string message, string? replacement, ImmutableArray<string> usings, TextSpan span, ImmutableArray<string> attributesToAdd)
    {
        Rule = rule;
        Node = node;
        Message = message;
        Replacement = replacement;
        Usings = usings;
        Span = span;
        AttributesToAdd = attributesToAdd;
    }

    public Rule Rule { get; }

    /// <summary>The matched node: the expression, statement or attribute; the declaration for a <c>require</c> rule; the name for a <c>forbid</c> rule.</summary>
    public SyntaxNode Node { get; }

    /// <summary>What is reported: the node's span, or the declaration's identifier for a <c>require</c> rule.</summary>
    public TextSpan Span { get; }

    public Location Location => Location.Create(Node.SyntaxTree, Span);

    /// <summary>The rule's message (or title) with placeholders filled from the matched code.</summary>
    public string Message { get; }

    /// <summary>
    /// The message with the rule id and file it came from, as diagnostics show it: <c>... (SR0001, SR0001-x.yaml)</c>, or for
    /// a store rule <c>... (SR4001, user store: repos/github.com/o/r/rules/SR4001-x.yaml)</c>, or for a rule pack's rule
    /// <c>... (SR5001, pack Sagaro.Rules.Essentials: SR5001-x.yaml)</c>.
    /// </summary>
    public string DisplayMessage => Rule.IsFromStore ? $"{Message} ({Rule.Id}, user store: {RulePaths.StoreDisplayPath(Rule.Path)})"
        : Rule.Pack is { } pack ? $"{Message} ({Rule.Id}, pack {pack}: {Rule.FileName})"
        : $"{Message} ({Rule.Id}, {Rule.FileName})";

    /// <summary>The filled <c>replace</c> template; null for a ban rule.</summary>
    public string? Replacement { get; }

    /// <summary>Namespaces the replacement needs (added by <see cref="RuleFixer"/> only where it doesn't already bind).</summary>
    public ImmutableArray<string> Usings { get; }

    /// <summary>For a <c>require</c> rule: the attributes (full type names) any one of which would fix it, each offered as a code fix.</summary>
    public ImmutableArray<string> AttributesToAdd { get; }
}
