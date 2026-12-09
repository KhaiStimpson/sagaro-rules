namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← createRule.</summary>
internal sealed class CreateRuleResult
{
    public string Id { get; set; } = "";

    public string Path { get; set; } = "";

    public string Content { get; set; } = "";

    /// <summary>csproj files the rule applies to: touch them so the IDE picks the new file up.</summary>
    public List<string> ProjectsToReload { get; set; } = [];
}
