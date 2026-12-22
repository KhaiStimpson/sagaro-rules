using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Rules;

/// <summary>What a <c>.sagaro</c> file is, when the build says so.</summary>
public enum SagaroFileKind
{
    Rule,
    Baseline,
    Dismissed,
}

/// <summary>
/// The <c>AdditionalFiles</c> metadata the package, install-local and rule packs put on their files (docs/store.md), read through
/// <c>CompilerVisibleItemMetadata</c>: <c>SagaroKind</c> (<c>rule</c>, <c>baseline</c>, <c>dismissed</c>),
/// <c>SagaroLayer</c> (<see cref="RuleLayers.ToName"/>), <c>SagaroPack</c> (a rule pack's package id, docs/packs.md) and <c>SagaroBaseDirectory</c> (the repo root or project folder
/// the file applies to). Files without metadata are classified by their path, as before.
/// </summary>
public readonly struct SagaroFileMetadata(SagaroFileKind? kind, RuleLayer? layer, string? baseDirectory, string? pack = null)
{
    public const string KindName = "SagaroKind";
    public const string LayerName = "SagaroLayer";
    public const string BaseDirectoryName = "SagaroBaseDirectory";

    public const string PackName = "SagaroPack";

    private const string Prefix = "build_metadata.AdditionalFiles.";

    public SagaroFileKind? Kind { get; } = kind;

    public RuleLayer? Layer { get; } = layer;

    public string? BaseDirectory { get; } = baseDirectory;

    /// <summary>The rule pack's package id.</summary>
    public string? Pack { get; } = pack;

    /// <summary>The metadata on <paramref name="file"/>; all null without <paramref name="options"/> or metadata.</summary>
    public static SagaroFileMetadata Of(AdditionalText file, AnalyzerConfigOptionsProvider? options)
    {
        if (options is null)
        {
            return default;
        }

        AnalyzerConfigOptions values = options.GetOptions(file);
        RuleLayer? layer = values.TryGetValue(Prefix + LayerName, out string? l) && RuleLayers.TryParse(l, out RuleLayer parsed) ? parsed : null;
        SagaroFileKind? kind = values.TryGetValue(Prefix + KindName, out string? k) ? ParseKind(k) : null;
        if (kind is null && layer is not null)
        {
            kind = SagaroFileKind.Rule;
        }

        return new SagaroFileMetadata(kind, layer, Text(values, BaseDirectoryName), Text(values, PackName));
    }

    private static string? Text(AnalyzerConfigOptions values, string name) =>
        values.TryGetValue(Prefix + name, out string? value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    /// <summary>
    /// The AdditionalFiles of one <paramref name="kind"/>, in order: a file with metadata is what the metadata says, any
    /// other is judged by <paramref name="isKindByPath"/>.
    /// </summary>
    internal static IEnumerable<(string Path, string Text, SagaroFileMetadata Metadata)> ReadFiles(
        ImmutableArray<AdditionalText> files,
        AnalyzerConfigOptionsProvider? options,
        SagaroFileKind kind,
        Func<string, bool> isKindByPath,
        CancellationToken cancellationToken)
    {
        foreach (AdditionalText file in files)
        {
            SagaroFileMetadata metadata = Of(file, options);
            if ((metadata.Kind is { } stated ? stated == kind : isKindByPath(file.Path)) && file.GetText(cancellationToken)?.ToString() is { } text)
            {
                yield return (file.Path, text, metadata);
            }
        }
    }

    private static SagaroFileKind? ParseKind(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "rule" => SagaroFileKind.Rule,
        "baseline" => SagaroFileKind.Baseline,
        "dismissed" => SagaroFileKind.Dismissed,
        _ => null,
    };
}
