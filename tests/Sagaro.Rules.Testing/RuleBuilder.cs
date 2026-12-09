using System.Text;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Testing;

/// <summary>
/// Builds a rule file. Only the fields you set are written, so the parser's defaults apply to the rest.
/// Defaults: id <c>SR0001</c>, match <c>System.DateTime.Now</c>, a repo-level file.
/// </summary>
public sealed class RuleBuilder
{
    private readonly List<string> _usings = [];
    private readonly List<string> _extraLines = [];
    private string _id = "SR0001";
    private string _match = "System.DateTime.Now";
    private string? _title;
    private string? _severity;
    private string? _message;
    private string? _replace;
    private bool? _enabled;
    private string _folder = TestPaths.RepoRules;
    private string? _fileName;

    public string Path => _folder + (_fileName ?? $"{_id}-rule.yaml");

    public RuleBuilder WithId(string id)
    {
        _id = id;
        return this;
    }

    public RuleBuilder WithTitle(string title)
    {
        _title = title;
        return this;
    }

    public RuleBuilder WithSeverity(string severity)
    {
        _severity = severity;
        return this;
    }

    public RuleBuilder WithMessage(string message)
    {
        _message = message;
        return this;
    }

    public RuleBuilder Matching(string match)
    {
        _match = match;
        return this;
    }

    public RuleBuilder ReplacingWith(string replace)
    {
        _replace = replace;
        return this;
    }

    public RuleBuilder WithUsing(string ns)
    {
        _usings.Add(ns);
        return this;
    }

    public RuleBuilder Disabled()
    {
        _enabled = false;
        return this;
    }

    /// <summary>Appends a raw line, e.g. to test keys the builder doesn't know.</summary>
    public RuleBuilder WithLine(string line)
    {
        _extraLines.Add(line);
        return this;
    }

    /// <summary>Puts the file in the repo root's <c>.sagaro/rules/</c> (the default).</summary>
    public RuleBuilder InRepo() => InFolder(TestPaths.RepoRules);

    /// <summary>Puts the file in the test project's <c>.sagaro/rules/</c>.</summary>
    public RuleBuilder InProject() => InFolder(TestPaths.ProjectRules);

    public RuleBuilder InFolder(string folder)
    {
        _folder = folder;
        return this;
    }

    public RuleBuilder NamedFile(string fileName)
    {
        _fileName = fileName;
        return this;
    }

    public string ToYaml()
    {
        StringBuilder yaml = new();
        yaml.Append("id: ").Append(_id).Append('\n');
        AppendIfSet(yaml, "title", _title);
        if (_severity is not null)
        {
            yaml.Append("severity: ").Append(_severity).Append('\n');
        }

        AppendIfSet(yaml, "message", _message);
        AppendIfSet(yaml, "match", _match);
        AppendIfSet(yaml, "replace", _replace);
        if (_enabled is false)
        {
            yaml.Append("enabled: false\n");
        }

        if (_usings.Count > 0)
        {
            yaml.Append("usings:\n");
            foreach (string ns in _usings)
            {
                yaml.Append("  - ").Append(ns).Append('\n');
            }
        }

        foreach (string line in _extraLines)
        {
            yaml.Append(line).Append('\n');
        }

        return yaml.ToString();
    }

    public RuleFile ToRuleFile() => new(Path, ToYaml());

    private static void AppendIfSet(StringBuilder yaml, string key, string? value)
    {
        if (value is not null)
        {
            yaml.Append(key).Append(": \"").Append(value.Replace("\"", "\\\"", StringComparison.Ordinal)).Append("\"\n");
        }
    }
}
