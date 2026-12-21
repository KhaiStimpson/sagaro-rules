using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>Every finding in one document.</summary>
internal sealed record DocumentFindings(Project Project, Document Document, ImmutableArray<RuleFinding> Findings);
