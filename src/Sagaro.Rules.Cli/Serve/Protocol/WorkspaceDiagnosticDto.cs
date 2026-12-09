namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A load warning or failure, as MSBuildWorkspace reports it.</summary>
internal sealed class WorkspaceDiagnosticDto
{
    /// <summary>failure | warning.</summary>
    public string Kind { get; set; } = "";

    public string Message { get; set; } = "";

    public string? Path { get; set; }
}
