using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Baselines;

/// <summary>
/// The baselines a project sees (its <c>.sagaro/baseline/*.json</c> AdditionalFiles), ready to tell which findings
/// are baselined: those are reported as hidden, new ones at full severity. A file that can't be read baselines nothing.
/// </summary>
public sealed class BaselineSet
{
    private const int CacheCapacity = 16;
    private static readonly object Gate = new();
    private static readonly Dictionary<string, BaselineSet> ByKey = new(StringComparer.Ordinal);

    private readonly Dictionary<string, List<(string Root, HashSet<string> Fingerprints)>> _byRule;

    private BaselineSet(Dictionary<string, List<(string Root, HashSet<string> Fingerprints)>> byRule, ImmutableArray<string> errors)
    {
        _byRule = byRule;
        Errors = errors;
    }

    public static BaselineSet Empty { get; } = new(new(StringComparer.OrdinalIgnoreCase), ImmutableArray<string>.Empty);

    public bool IsEmpty => _byRule.Count == 0;

    /// <summary>Baseline files that couldn't be read, as <c>path: reason</c>.</summary>
    public ImmutableArray<string> Errors { get; }

    /// <summary>
    /// Builds the set from (path, text) pairs; anything that isn't a baseline file is skipped. A file with a
    /// <see cref="RuleFile.BaseDirectory"/> (a store baseline) is relative to that folder, else to the folder holding its
    /// <c>.sagaro</c>. Two baselines for one rule (the repo's and the store's) are merged.
    /// </summary>
    public static BaselineSet Create(IEnumerable<RuleFile> files) => Create(files, f => BaselineFile.IsBaselineFile(f.Path));

    /// <summary>Builds the set from files that are all baselines, wherever they are (the store's <c>baseline/</c> isn't under <c>.sagaro</c>).</summary>
    public static BaselineSet CreateFromBaselines(IEnumerable<RuleFile> baselines) => Create(baselines, _ => true);

    private static BaselineSet Create(IEnumerable<RuleFile> files, Func<RuleFile, bool> isBaseline)
    {
        Dictionary<string, List<(string Root, HashSet<string> Fingerprints)>> byRule = new(StringComparer.OrdinalIgnoreCase);
        ImmutableArray<string>.Builder errors = ImmutableArray.CreateBuilder<string>();
        foreach (RuleFile file in files.Where(isBaseline))
        {
            BaselineParseResult parsed = BaselineFile.Parse(file.Text, RulePaths.FileNameWithoutExtension(file.Path));
            if (parsed.Baseline is not { } baseline)
            {
                errors.Add(file.Path + ": " + parsed.Error);
                continue;
            }

            if (!byRule.TryGetValue(baseline.RuleId, out List<(string Root, HashSet<string> Fingerprints)>? sets))
            {
                byRule[baseline.RuleId] = sets = [];
            }

            sets.Add((file.BaseDirectory is { Length: > 0 } b ? RulePaths.Normalize(b).TrimEnd('/') : BaselineFile.RootOf(file.Path), new HashSet<string>(baseline.Entries.Select(e => e.Fingerprint), StringComparer.Ordinal)));
        }

        return byRule.Count == 0 && errors.Count == 0 ? Empty : new BaselineSet(byRule, errors.ToImmutable());
    }

    /// <summary>The baselines among a project's AdditionalFiles, parsed once per distinct content (the analyzer calls this per compilation).</summary>
    public static BaselineSet FromAdditionalFiles(ImmutableArray<AdditionalText> additionalFiles, CancellationToken cancellationToken) =>
        FromAdditionalFiles(additionalFiles, options: null, cancellationToken);

    /// <summary>As above, also taking store baselines (<c>SagaroKind=baseline</c> metadata, <see cref="SagaroFileMetadata"/>).</summary>
    public static BaselineSet FromAdditionalFiles(ImmutableArray<AdditionalText> additionalFiles, AnalyzerConfigOptionsProvider? options, CancellationToken cancellationToken)
    {
        List<RuleFile> files = [];
        foreach (AdditionalText file in additionalFiles)
        {
            SagaroFileMetadata metadata = SagaroFileMetadata.Of(file, options);
            bool isBaseline = metadata.Kind == SagaroFileKind.Baseline || (metadata.Kind is null && BaselineFile.IsBaselineFile(file.Path));
            if (isBaseline && file.GetText(cancellationToken)?.ToString() is { } text)
            {
                files.Add(new RuleFile(file.Path, text, layer: null, metadata.BaseDirectory ?? (metadata.Kind is null ? null : "")));
            }
        }

        if (files.Count == 0)
        {
            return Empty;
        }

        string key = CompiledRuleSetCache.KeyOf(files);
        lock (Gate)
        {
            if (ByKey.TryGetValue(key, out BaselineSet? cached))
            {
                return cached;
            }
        }

        BaselineSet created = Create(files, _ => true);
        lock (Gate)
        {
            if (ByKey.Count >= CacheCapacity)
            {
                ByKey.Clear();
            }

            ByKey[key] = created;
        }

        return created;
    }

    /// <summary>True when <paramref name="ruleId"/> has a baseline.</summary>
    public bool HasBaseline(string ruleId) => _byRule.ContainsKey(RuleIds.Normalize(ruleId));

    /// <summary>
    /// The findings among <paramref name="fileFindings"/> (all findings of one file) that a baseline records.
    /// <paramref name="filePath"/> is the file's absolute path; it is made relative to each baseline's repo root.
    /// </summary>
    public ImmutableHashSet<RuleFinding> Baselined(IReadOnlyList<RuleFinding> fileFindings, string? filePath)
    {
        if (IsEmpty || fileFindings.Count == 0 || string.IsNullOrEmpty(filePath))
        {
            return ImmutableHashSet<RuleFinding>.Empty;
        }

        ImmutableHashSet<RuleFinding>.Builder baselined = ImmutableHashSet.CreateBuilder<RuleFinding>();
        foreach (IGrouping<string, RuleFinding> group in fileFindings.GroupBy(f => RuleIds.Normalize(f.Rule.Id), StringComparer.OrdinalIgnoreCase))
        {
            if (!_byRule.TryGetValue(group.Key, out List<(string Root, HashSet<string> Fingerprints)>? baselines))
            {
                continue;
            }

            foreach ((string root, HashSet<string> fingerprints) in baselines)
            {
                if (RulePaths.RelativeTo(root, filePath!) is not { } relative)
                {
                    continue;
                }

                foreach (FingerprintedFinding fingerprinted in BaselineFingerprint.ForFile(group, relative))
                {
                    if (fingerprints.Contains(fingerprinted.Entry.Fingerprint))
                    {
                        baselined.Add(fingerprinted.Finding);
                    }
                }
            }
        }

        return baselined.ToImmutable();
    }
}
