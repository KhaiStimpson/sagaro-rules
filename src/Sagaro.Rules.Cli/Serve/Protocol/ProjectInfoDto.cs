namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>One analyzed project.</summary>
internal sealed class ProjectInfoDto
{
    /// <summary>The assembly name (what scope.projects globs match).</summary>
    public string Name { get; set; } = "";

    /// <summary>The absolute csproj path.</summary>
    public string Path { get; set; } = "";
}
