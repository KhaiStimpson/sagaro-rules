using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>
/// Solution-wide "unused wrapper" and "wrapper loses nullability": a wrapper declared in one project is checked
/// against direct calls in every project that can see it.
/// </summary>
internal static class UnusedWrapperDiscovery
{
    public static IEnumerable<Suggestion> Find(IReadOnlyList<DiscoveryProject> projects, DiscoveryOptions options, CancellationToken cancellationToken)
    {
        foreach (DiscoveryProject owner in projects)
        {
            foreach (Wrapper wrapper in WrapperDetector.FindWrappers(owner.Compilation, cancellationToken))
            {
                if (SourceLocations.IsGenerated(wrapper.WrapperMethod.DeclaringSyntaxReferences[0].SyntaxTree))
                {
                    continue;
                }

                IReadOnlyList<NullabilityGap> gaps = WrapperNullability.FindGaps(wrapper);
                Suggestion? nullability = gaps.Count == 0 ? null : NullabilitySuggestion(wrapper, gaps);
                if (nullability is not null)
                {
                    yield return nullability;
                }

                if (SuggestionCoverage.CoversWrapper(options.ExistingRules, wrapper))
                {
                    continue;
                }

                List<DiscoveryProject> visible = projects.Where(p => CanSee(p, owner, wrapper)).ToList();
                List<InvocationExpressionSyntax> calls = visible
                    .SelectMany(p => WrapperDetector.FindDirectCalls(wrapper, p.Compilation, cancellationToken))
                    .Where(c => !SourceLocations.IsGenerated(c.SyntaxTree))
                    .ToList();
                if (calls.Count == 0)
                {
                    continue;
                }

                bool mentionGaps = nullability is not null && !options.DismissedIds.Contains(nullability.Id);
                yield return UnusedSuggestion(wrapper, calls, mentionGaps ? gaps : [], visible.Count < projects.Count ? visible : null, options);
            }
        }
    }

    private static bool CanSee(DiscoveryProject project, DiscoveryProject owner, Wrapper wrapper)
    {
        if (ReferenceEquals(project, owner))
        {
            return true;
        }

        for (ISymbol? s = wrapper.WrapperMethod; s is not null and not INamespaceSymbol; s = s.ContainingSymbol)
        {
            if (s.DeclaredAccessibility != Accessibility.Public)
            {
                return false;
            }
        }

        string? ownerAssembly = owner.Compilation.AssemblyName;
        return project.Compilation.ReferencedAssemblyNames.Any(a => a.Name == ownerAssembly);
    }

    private static Suggestion UnusedSuggestion(
        Wrapper wrapper,
        List<InvocationExpressionSyntax> calls,
        IReadOnlyList<NullabilityGap> gaps,
        List<DiscoveryProject>? scope,
        DiscoveryOptions options)
    {
        int files = calls.Select(c => c.SyntaxTree.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        string where = $"{WrapperMessages.Bypassed(wrapper, calls.Count)} in {SourceLocations.Plural(files, "file", "files")}";
        string explanation = $"{where} still {(calls.Count == 1 ? "calls" : "call")} it directly."
            + (gaps.Count == 0 ? "" : $" Accept it, but first copy {WrapperMessages.CopyList(gaps)}, or the rewritten calls will get nullable warnings (CS8604).");

        RuleDraft draft = new()
        {
            Title = WrapperMessages.RuleTitle(wrapper),
            Message = $"Use {wrapper.Replace} instead of {wrapper.WrappedDisplay}",
            Match = wrapper.Match,
            Replace = wrapper.Replace,
            CreatedFrom = "discovery (unused wrapper)",
        };
        if (wrapper.Usings.Length > 0)
        {
            draft.Usings.Add(wrapper.Usings);
        }

        foreach (string name in scope?.Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal) ?? Enumerable.Empty<string>())
        {
            draft.ScopeProjects.Add(name);
        }

        SuggestionEvidence evidence = new(
            calls.Count,
            calls.Count,
            $"{SourceLocations.Plural(calls.Count, "call site", "call sites")} in {SourceLocations.Plural(files, "file", "files")} call {WrapperMessages.Api(wrapper)} directly",
            SourceLocations.Ordered(calls.Select(SourceLocations.From), options.MaxEvidenceLocations));
        return new Suggestion(SuggestionFingerprint.ForUnusedWrapper(wrapper), SuggestionKind.UnusedWrapper, draft.Title, explanation, evidence, draft, []);
    }

    private static Suggestion NullabilitySuggestion(Wrapper wrapper, IReadOnlyList<NullabilityGap> gaps)
    {
        string name = wrapper.WrapperMethod.Name;
        string explanation = $"{WrapperMessages.Missing(wrapper, gaps)} {WrapperMessages.Consequence(wrapper)} Copy {WrapperMessages.CopyList(gaps)}.";
        Location declaration = wrapper.WrapperMethod.Locations[0];
        SuggestionEvidence evidence = new(
            gaps.Count,
            gaps.Count,
            $"{SourceLocations.Plural(gaps.Count, "attribute", "attributes")} missing on {name}()",
            declaration.SourceTree is { } tree ? [SourceLocations.From(tree, declaration.SourceSpan)] : []);
        return new Suggestion(
            SuggestionFingerprint.ForWrapperNullability(wrapper),
            SuggestionKind.WrapperNullability,
            $"{name}() drops the nullability attributes of {WrapperMessages.Api(wrapper)}",
            explanation,
            evidence,
            null,
            gaps);
    }
}
