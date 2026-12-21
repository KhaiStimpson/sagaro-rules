using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Cli.Checking;

/// <summary>What a check found, and what it left out.</summary>
internal sealed record CheckReport(IReadOnlyList<CheckFinding> Findings, int FilesChecked, int Baselined, IReadOnlyList<string> Warnings);

/// <summary>One finding: 1-based line and column, and the replacement when the rule has one.</summary>
internal sealed record CheckFinding(string Path, int Line, int Column, string Severity, string RuleId, string Message, RuleLayer Layer, string RuleFile, string? Replacement);
