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
/// The <c>AdditionalFiles</c> metadata the package and install-local put on store files (docs/store.md), read through
/// <c>CompilerVisibleItemMetadata</c>: <c>SagaroKind</c> (<c>rule</c>, <c>baseline</c>, <c>dismissed</c>),
/// <c>SagaroLayer</c> (<see cref="RuleLayers.ToName"/>) and <c>SagaroBaseDirectory</c> (the repo root or project folder
/// the file applies to). Files without metadata are classified by their path, as before.
/// </summary>
public readonly struct SagaroFileMetadata
{
    public const string KindName = "SagaroKind";
    public const string LayerName = "SagaroLayer";
    public const string BaseDirectoryName = "SagaroBaseDirectory";

    private const string Prefix = "build_metadata.AdditionalFiles.";

    public SagaroFileMetadata(SagaroFileKind? kind, RuleLayer? layer, string? baseDirectory)
    {
        Kind = kind;
        Layer = layer;
        BaseDirectory = baseDirectory;
    }

    public SagaroFileKind? Kind { get; }

    public RuleLayer? Layer { get; }

    public string? BaseDirectory { get; }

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

        string? baseDirectory = values.TryGetValue(Prefix + BaseDirectoryName, out string? b) && !string.IsNullOrWhiteSpace(b) ? b.Trim() : null;
        return new SagaroFileMetadata(kind, layer, baseDirectory);
    }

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
