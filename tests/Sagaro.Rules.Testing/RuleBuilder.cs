using System.Text;
using Sagaro.Rules.Core.Authoring;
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
    private readonly List<string> _include = [];
    private readonly List<string> _exclude = [];
    private readonly List<string> _projects = [];
    private readonly List<string> _forbidNamespaces = [];
    private string _id = "SR0001";
    private string? _match = "System.DateTime.Now";
    private List<string>? _matches;
    private string? _title;
    private string? _severity;
    private string? _message;
    private string? _replace;
    private string? _helpUrl;
    private string? _bad;
    private string? _good;
    private bool? _enabled;
    private bool _forbid;
    private (string On, string[] AnyAttribute)? _require;
    private string? _derivesFrom;
    private string? _withAttribute;
    private string _folder = TestPaths.RepoRules;
    private string? _fileName;

    private RuleLayer? _layer;
    private string? _baseDirectory;
    private string? _pack;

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

    /// <summary>Writes <c>match</c> as a block list of several patterns.</summary>
    public RuleBuilder MatchingAny(params string[] patterns)
    {
        _matches = [.. patterns];
        _match = null;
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

    public RuleBuilder WithHelpUrl(string url)
    {
        _helpUrl = url;
        return this;
    }

    /// <summary>Adds <c>examples</c>, written as <c>|</c> blocks.</summary>
    public RuleBuilder WithExamples(string? bad, string? good)
    {
        _bad = bad;
        _good = good;
        return this;
    }

    /// <summary>Adds <c>scope.include</c> globs.</summary>
    public RuleBuilder Including(params string[] globs)
    {
        _include.AddRange(globs);
        return this;
    }

    /// <summary>Adds <c>scope.exclude</c> globs.</summary>
    public RuleBuilder Excluding(params string[] globs)
    {
        _exclude.AddRange(globs);
        return this;
    }

    /// <summary>Adds <c>scope.projects</c> assembly-name globs.</summary>
    public RuleBuilder InProjects(params string[] assemblyGlobs)
    {
        _projects.AddRange(assemblyGlobs);
        return this;
    }

    /// <summary>Makes this a <c>require</c> rule (and drops <c>match</c>).</summary>
    public RuleBuilder Requiring(string on, params string[] anyAttribute)
    {
        _require = (on, anyAttribute);
        _match = null;
        return this;
    }

    /// <summary>Adds <c>require.derivesFrom</c>.</summary>
    public RuleBuilder DerivingFrom(string baseType)
    {
        _derivesFrom = baseType;
        return this;
    }

    /// <summary>Adds <c>require.withAttribute</c>.</summary>
    public RuleBuilder WithAttributeFilter(string attribute)
    {
        _withAttribute = attribute;
        return this;
    }

    /// <summary>Makes this a <c>forbid</c> rule (and drops <c>match</c>).</summary>
    public RuleBuilder Forbidding(params string[] namespaces)
    {
        _forbid = true;
        _forbidNamespaces.AddRange(namespaces);
        _match = null;
        return this;
    }

    /// <summary>Only <c>id</c> and <c>enabled: true</c>: switches an inherited rule on.</summary>
    public RuleBuilder SwitchingOn()
    {
        _match = null;
        return WithLine("enabled: true");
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
        AppendIfSet(yaml, "helpUrl", _helpUrl);
        AppendIfSet(yaml, "match", _match);
        if (_matches is not null)
        {
            yaml.Append("match:\n");
            foreach (string pattern in _matches)
            {
                yaml.Append("  - ").Append(RuleParser.Quote(pattern)).Append('\n');
            }
        }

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

        if (_bad is not null || _good is not null)
        {
            yaml.Append("examples:\n");
            AppendBlock(yaml, "bad", _bad);
            AppendBlock(yaml, "good", _good);
        }

        if (_include.Count + _exclude.Count + _projects.Count > 0)
        {
            yaml.Append("scope:\n");
            AppendFlowList(yaml, "  include", _include);
            AppendFlowList(yaml, "  exclude", _exclude);
            AppendFlowList(yaml, "  projects", _projects);
        }

        if (_require is { } require)
        {
            yaml.Append("require:\n  on: ").Append(require.On).Append('\n');
            AppendIfSet(yaml, "  derivesFrom", _derivesFrom);
            AppendIfSet(yaml, "  withAttribute", _withAttribute);
            AppendFlowList(yaml, "  anyAttribute", require.AnyAttribute);
        }

        if (_forbid)
        {
            yaml.Append("forbid:\n");
            AppendFlowList(yaml, "  namespaces", _forbidNamespaces);
        }

        foreach (string line in _extraLines)
        {
            yaml.Append(line).Append('\n');
        }

        return yaml.ToString();
    }

    public RuleFile ToRuleFile() => new(Path, ToYaml(), _layer, _baseDirectory, _pack);

    /// <summary>A store rule: global, user repo or user project layer, in a store-shaped folder under <see cref="TestPaths.StoreRoot"/>.</summary>
    public RuleBuilder InStore(RuleLayer layer)
    {
        _layer = layer;
        _baseDirectory = layer == RuleLayer.UserProject ? TestPaths.ProjectDirectory : TestPaths.RepoRoot;
        return InFolder(layer switch
        {
            RuleLayer.Global => TestPaths.StoreRoot + @"global\rules\",
            RuleLayer.UserRepo => TestPaths.StoreRoot + @"repos\github.com\owner\repo\rules\",
            _ => TestPaths.StoreRoot + @"repos\github.com\owner\repo\projects\src\Test\rules\",
        });
    }

    /// <summary>A rule in version 1.2.0 of the installed rule pack <paramref name="pack"/>.</summary>
    public RuleBuilder InPack(string pack = "Contoso.Rules")
    {
        _layer = RuleLayer.Pack;
        _pack = pack;
        _baseDirectory = TestPaths.RepoRoot;
        return InFolder(TestPaths.PackageCache + pack.ToLowerInvariant() + @"\1.2.0\sagaro\rules\");
    }

    /// <summary>Loads the file at <paramref name="layer"/> (the default is from its path).</summary>
    public RuleBuilder AtLayer(RuleLayer layer)
    {
        _layer = layer;
        return this;
    }

    private static void AppendIfSet(StringBuilder yaml, string key, string? value)
    {
        if (value is not null)
        {
            yaml.Append(key).Append(": ").Append(RuleParser.Quote(value)).Append('\n');
        }
    }

    private static void AppendBlock(StringBuilder yaml, string key, string? value)
    {
        if (value is null)
        {
            return;
        }

        yaml.Append("  ").Append(key).Append(": |\n");
        foreach (string line in value.TrimEnd('\n').Split('\n'))
        {
            yaml.Append("    ").Append(line).Append('\n');
        }
    }

    private static void AppendFlowList(StringBuilder yaml, string key, IReadOnlyCollection<string> items)
    {
        if (items.Count > 0)
        {
            yaml.Append(key).Append(": [").Append(string.Join(", ", items.Select(RuleParser.Quote))).Append("]\n");
        }
    }
}
