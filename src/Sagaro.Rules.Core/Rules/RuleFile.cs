namespace Sagaro.Rules.Core.Rules;

/// <summary>A rule file's path and contents, from disk, an AdditionalText or a PR diff.</summary>
public sealed class RuleFile
{
    public RuleFile(string path, string text)
    {
        Path = path;
        Text = text;
    }

    public string Path { get; }

    public string Text { get; }
}
