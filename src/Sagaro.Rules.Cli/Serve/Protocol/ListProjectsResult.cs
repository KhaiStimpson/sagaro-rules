namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← listProjects: the projects the server analyzes (analyzer-only projects left out), by name.</summary>
internal sealed class ListProjectsResult
{
    public List<ProjectInfoDto> Projects { get; set; } = [];
}
