namespace Sagaro.Rules.Cli.Testing;

/// <summary>A problem in a rule file (what the analyzer reports as SR9999). A warning doesn't stop the rule.</summary>
internal sealed class RuleProblem(string path, int line, bool isWarning, string message)
{
    public string Path { get; } = path;

    public int Line { get; } = line;

    public bool IsWarning { get; } = isWarning;

    public string Message { get; } = message;
}
