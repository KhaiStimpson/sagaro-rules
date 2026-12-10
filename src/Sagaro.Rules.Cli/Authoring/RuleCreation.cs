using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Cli.Authoring;

/// <summary>A rule file written (or, for a dry run, what would be written), or why not.</summary>
internal sealed class RuleCreation
{
    private RuleCreation(string id, string path, string content, IReadOnlyList<string> projectsToReload, string? error, RuleLayer layer = RuleLayer.Repo)
    {
        Layer = layer;
        Id = id;
        Path = path;
        Content = content;
        ProjectsToReload = projectsToReload;
        Error = error;
    }

    public string Id { get; }

    public string Path { get; }

    public string Content { get; }

    /// <summary>The csproj files the new rule applies to: an IDE reloads them so the new file is picked up.</summary>
    public IReadOnlyList<string> ProjectsToReload { get; }

    public string? Error { get; }

    /// <summary>The layer the file is at (an edited rule keeps its own).</summary>
    public RuleLayer Layer { get; }

    public static RuleCreation Success(string id, string path, string content, IReadOnlyList<string> projectsToReload, RuleLayer layer = RuleLayer.Repo) => new(id, path, content, projectsToReload, null, layer);

    public static RuleCreation Failure(string error) => new("", "", "", [], error);
}
