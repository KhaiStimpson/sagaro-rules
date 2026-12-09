namespace Sagaro.Rules.Cli.Authoring;

/// <summary>A rule file written (or, for a dry run, what would be written), or why not.</summary>
internal sealed class RuleCreation
{
    private RuleCreation(string id, string path, string content, IReadOnlyList<string> projectsToReload, string? error)
    {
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

    public static RuleCreation Success(string id, string path, string content, IReadOnlyList<string> projectsToReload) => new(id, path, content, projectsToReload, null);

    public static RuleCreation Failure(string error) => new("", "", "", [], error);
}
