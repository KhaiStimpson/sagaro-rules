using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>Converts between the protocol's DTOs (the webview's types.ts) and Core's types.</summary>
internal static class ProtocolMapper
{
    private static readonly Regex KeyLine = new(@"^( *)([A-Za-z][A-Za-z0-9]*):( |$)", RegexOptions.Compiled);

    public static RuleDraftDto FromDraft(RuleDraft draft) => new()
    {
        Title = draft.Title,
        Message = draft.Message,
        Severity = draft.Severity,
        Match = draft.ForbidNamespaces.Count > 0 ? null : draft.Match,
        Replace = draft.ForbidNamespaces.Count > 0 ? null : draft.Replace,
        Usings = draft.Usings.Count == 0 ? null : [.. draft.Usings],
        Forbid = draft.ForbidNamespaces.Count == 0 ? null : new RuleForbidDto { Namespaces = [.. draft.ForbidNamespaces] },
        Scope = draft.ScopeProjects.Count == 0 ? null : new RuleScopeDto { Projects = [.. draft.ScopeProjects] },
    };

    public static RuleDraftDto FromRule(Rule rule) => new()
    {
        Id = rule.Id,
        Title = rule.Title,
        Severity = rule.Severity,
        Message = rule.Message,
        Enabled = rule.Enabled ? null : false,
        HelpUrl = rule.HelpUrl,
        Match = rule.Kind == RuleKind.Match ? rule.Match : null,
        Replace = rule.Replace,
        Usings = rule.Usings.Count == 0 ? null : [.. rule.Usings],
        Require = rule.Require is { } r ? new RuleRequireDto { On = r.On, DerivesFrom = r.DerivesFrom, WithAttribute = r.WithAttribute, AnyAttribute = [.. r.AnyAttribute] } : null,
        Forbid = rule.Forbid is { } f ? new RuleForbidDto { Namespaces = [.. f.Namespaces] } : null,
        Examples = rule.Examples is { } e ? new RuleExamplesDto { Bad = e.Bad, Good = e.Good } : null,
        Scope = rule.Scope is { IsEmpty: false } s ? new RuleScopeDto { Include = [.. s.Include], Exclude = [.. s.Exclude], Projects = [.. s.Projects] } : null,
    };

    /// <summary>The draft as a whole rule (every field), for rendering to a rule file.</summary>
    public static Rule ToRule(RuleDraftDto dto, string id)
    {
        Rule rule = new()
        {
            Id = id,
            Title = string.IsNullOrWhiteSpace(dto.Title) ? id : dto.Title!,
            Message = string.IsNullOrEmpty(dto.Message) ? null : dto.Message,
            Severity = string.IsNullOrWhiteSpace(dto.Severity) ? "warning" : dto.Severity!,
            Enabled = dto.Enabled ?? true,
            HelpUrl = string.IsNullOrWhiteSpace(dto.HelpUrl) ? null : dto.HelpUrl,
            Match = dto.Match ?? "",
            Replace = string.IsNullOrEmpty(dto.Replace) ? null : dto.Replace,
        };
        AddAll(rule.Usings, dto.Usings);
        if (dto.Require is { } require)
        {
            rule.Require = new RequireSpec { On = require.On, DerivesFrom = Blank(require.DerivesFrom), WithAttribute = Blank(require.WithAttribute) };
            AddAll(rule.Require.AnyAttribute, require.AnyAttribute);
        }

        if (dto.Forbid is { } forbid)
        {
            rule.Forbid = new ForbidSpec();
            AddAll(rule.Forbid.Namespaces, forbid.Namespaces);
        }

        if (dto.Scope is { } scope)
        {
            rule.Scope = new RuleScope();
            AddAll(rule.Scope.Include, scope.Include);
            AddAll(rule.Scope.Exclude, scope.Exclude);
            AddAll(rule.Scope.Projects, scope.Projects);
        }

        if (dto.Examples is { } examples && (!string.IsNullOrEmpty(examples.Bad) || !string.IsNullOrEmpty(examples.Good)))
        {
            rule.Examples = new RuleExamples { Bad = Blank(examples.Bad), Good = Blank(examples.Good) };
        }

        return rule;
    }

    public static string ToYaml(RuleDraftDto dto, string id, string? headerComment = null) => RuleFileWriter.Render(ToRule(dto, id), headerComment);

    /// <summary>A suggestion as the UI shows it; null for one with no rule to write (a wrapper's missing nullability attributes, which the unused-wrapper suggestion's explanation already mentions).</summary>
    public static SuggestionDto? FromSuggestion(Suggestion suggestion, bool dismissed)
    {
        if (suggestion.Draft is not { } draft)
        {
            return null;
        }

        return new SuggestionDto
        {
            Id = suggestion.Id,
            Kind = Camel(suggestion.Kind.ToString()),
            Title = suggestion.Title,
            Explanation = suggestion.Explanation,
            Count = suggestion.Evidence.Count,
            Evidence = [.. suggestion.Evidence.Locations.Select(l => new EvidenceDto
            {
                Path = l.FilePath,
                Range = new RangeDto { Start = new PositionDto { Line = l.Line - 1, Character = l.Column - 1 }, End = new PositionDto { Line = l.Line - 1, Character = l.Column - 1 } },
                Text = l.Snippet,
            })],
            Draft = FromDraft(draft),
            Dismissed = dismissed ? true : null,
        };
    }

    public static RangeDto ToRange(LinePositionSpan span) => new()
    {
        Start = new PositionDto { Line = span.Start.Line, Character = span.Start.Character },
        End = new PositionDto { Line = span.End.Line, Character = span.End.Character },
    };

    /// <summary>
    /// A rule-file problem as a <see cref="ProtocolError"/>: <see cref="ProtocolError.Field"/> is the key on the problem's line
    /// of <paramref name="yaml"/> (the file the draft rendered to), e.g. <c>match</c> or <c>scope.include</c>.
    /// </summary>
    public static ProtocolError ToError(RuleLoadError error, string? yaml) => new()
    {
        Message = error.Message,
        Field = yaml is null || (error.Span.Length == 0 && error.LineSpan.Start.Line == 0 && error.Span.Start == 0) ? null : FieldAt(yaml, error.LineSpan.Start.Line),
    };

    public static RuleFileError ToFileError(RuleLoadError error) => new()
    {
        Path = error.Path,
        Message = error.Message,
        Line = error.Line,
        Severity = error.IsWarning ? "warning" : "error",
    };

    public static string Camel(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>The (dotted) key on 0-based <paramref name="line"/> of a rule file, or of the section or block it is in.</summary>
    public static string? FieldAt(string yaml, int line)
    {
        string[] lines = yaml.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        string? top = null;
        string? nested = null;
        for (int i = 0; i < lines.Length && i <= line; i++)
        {
            Match key = KeyLine.Match(lines[i]);
            if (!key.Success)
            {
                continue;
            }

            if (key.Groups[1].Length == 0)
            {
                top = key.Groups[2].Value;
                nested = null;
            }
            else if (key.Groups[1].Length == 2)
            {
                nested = key.Groups[2].Value;
            }
        }

        return top is null ? null : nested is null ? top : top + "." + nested;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static void AddAll(IList<string> target, IEnumerable<string>? items)
    {
        foreach (string item in (items ?? []).Where(i => !string.IsNullOrWhiteSpace(i)))
        {
            target.Add(item);
        }
    }
}
