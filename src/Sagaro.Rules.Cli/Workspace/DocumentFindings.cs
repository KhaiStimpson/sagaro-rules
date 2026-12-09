using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>Every finding in one document.</summary>
internal sealed class DocumentFindings(Project project, Document document, ImmutableArray<RuleFinding> findings)
{
    public Project Project { get; } = project;

    public Document Document { get; } = document;

    public ImmutableArray<RuleFinding> Findings { get; } = findings;
}
