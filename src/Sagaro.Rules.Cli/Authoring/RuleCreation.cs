using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Cli.Authoring;

/// <summary>A rule file written (or, for a dry run, what would be written), or why not.</summary>
/// <param name="Id">The rule's id.</param>
/// <param name="Path">The file.</param>
/// <param name="Content">Its text.</param>
/// <param name="ProjectsToReload">The csproj files the new rule applies to: an IDE reloads them so the new file is picked up.</param>
/// <param name="Error">Why nothing was written; the rest is empty then.</param>
/// <param name="Layer">The layer the file is at (an edited rule keeps its own).</param>
internal sealed record RuleCreation(string Id, string Path, string Content, IReadOnlyList<string> ProjectsToReload, string? Error, RuleLayer Layer)
{
    public static RuleCreation Success(string id, string path, string content, IReadOnlyList<string> projectsToReload, RuleLayer layer) => new(id, path, content, projectsToReload, null, layer);

    public static RuleCreation Failure(string error) => new("", "", "", [], error, RuleLayer.Repo);
}
