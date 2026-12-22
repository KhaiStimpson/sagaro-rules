using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// A rule file's path and contents, from disk, an AdditionalText or a PR diff, with the layer it was loaded from.
/// Without a <see cref="Layer"/>, the loader works it out from the path (a <c>.sagaro/rules/</c> folder: the
/// shallowest is the repo layer, deeper ones project layers), as before the user store existed.
/// </summary>
public sealed class RuleFile(string path, string text, RuleLayer? layer = null, string? baseDirectory = null, string? pack = null)
{
    public string Path { get; } = path;

    public string Text { get; } = text;

    /// <summary>The layer, when the caller knows it (store files always have one).</summary>
    public RuleLayer? Layer { get; } = layer;

    /// <summary>
    /// The folder the rule's scope globs are relative to, when it isn't the folder holding the file's <c>.sagaro</c>
    /// (store and pack files: the repo root, or the project folder for the user project layer).
    /// </summary>
    public string? BaseDirectory { get; } = baseDirectory;

    /// <summary>The rule pack (NuGet package id) the file came in, at <see cref="RuleLayer.Pack"/>.</summary>
    public string? Pack { get; } = pack;
}
