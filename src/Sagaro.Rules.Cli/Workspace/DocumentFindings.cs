using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Core.Evaluation;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// Every finding in one document, and the findings in its project that a build suppresses. Baselines are matched against
/// <paramref name="Findings"/>, as in the analyzer: a fingerprint counts identical code, suppressed or not.
/// </summary>
internal sealed record DocumentFindings(Project Project, Document Document, ImmutableArray<RuleFinding> Findings, ImmutableHashSet<RuleFinding> Suppressed);
