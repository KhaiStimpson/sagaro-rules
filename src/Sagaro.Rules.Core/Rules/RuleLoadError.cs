namespace Sagaro.Rules.Core.Rules;

/// <summary>A problem with one rule file, reported as SR9999 by the analyzer.</summary>
public sealed class RuleLoadError
{
    public RuleLoadError(string path, string message)
    {
        Path = path;
        Message = message;
    }

    public string Path { get; }

    public string Message { get; }
}
