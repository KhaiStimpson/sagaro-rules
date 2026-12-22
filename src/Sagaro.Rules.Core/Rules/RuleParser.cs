using System.Text;
using Sagaro.Rules.Core.Scoping;
using Sagaro.Rules.Core.Yaml;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Parses a rule file (format v1, docs/rule-format.md) into a <see cref="Rule"/>, collecting every problem with
/// the line it is on. Unknown keys are warnings; everything else that's wrong stops the rule from running.
/// </summary>
public static class RuleParser
{
    /// <summary>The severities a rule file may use.</summary>
    public static IReadOnlyList<string> Severities { get; } = ["error", "warning", "info", "hidden"];

    private static readonly string[] TopKeys =
        ["id", "title", "severity", "message", "enabled", "helpUrl", "match", "replace", "usings", "examples", "scope", "require", "forbid"];

    private static readonly string[] ExampleKeys = ["bad", "good"];
    private static readonly string[] ScopeKeys = ["include", "exclude", "projects"];
    private static readonly string[] RequireKeys = ["on", "derivesFrom", "withAttribute", "anyAttribute"];
    private static readonly string[] ForbidKeys = ["namespaces"];

    public static RuleParseResult Parse(string path, string text)
    {
        YamlDocument document = YamlReader.Read(text);
        Rule rule = new() { Path = path };
        Context context = new(path, rule);
        foreach (YamlProblem problem in document.Problems)
        {
            context.Errors.Add(new RuleLoadError(path, problem.Message, problem.Span, problem.LineSpan, isWarning: false));
        }

        foreach (YamlEntry entry in document.Entries)
        {
            rule.KeyLocations[entry.Key] = new Rule.KeyLocation(entry.Span, entry.LineSpan);
            ReadTopLevel(context, entry);
        }

        Validate(context);
        if (string.IsNullOrWhiteSpace(rule.Title))
        {
            rule.Title = rule.Id;
        }

        return new RuleParseResult(string.IsNullOrWhiteSpace(rule.Id) ? null : rule, context.Errors);
    }

    /// <summary>Quotes a value for writing to a rule file (YAML double quotes).</summary>
    public static string Quote(string value)
    {
        StringBuilder sb = new("\"");
        foreach (char c in value)
        {
            sb.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ => c.ToString(),
            });
        }

        sb.Append('"');
        return sb.ToString();
    }

    private static void ReadTopLevel(Context c, YamlEntry entry)
    {
        Rule rule = c.Rule;
        switch (entry.Key)
        {
            case "id":
                rule.Id = c.Scalar(entry) ?? "";
                break;
            case "title":
                rule.Title = c.Scalar(entry) ?? "";
                break;
            case "severity":
                ReadSeverity(c, entry);
                break;
            case "message":
                rule.Message = c.Scalar(entry);
                break;
            case "enabled":
                ReadEnabled(c, entry);
                break;
            case "helpUrl":
                ReadHelpUrl(c, entry);
                break;
            case "match":
                foreach (string pattern in c.List(entry))
                {
                    rule.Matches.Add(pattern);
                }

                break;
            case "replace":
                rule.Replace = c.Scalar(entry);
                break;
            case "usings":
                foreach (string ns in c.List(entry))
                {
                    rule.Usings.Add(ns);
                }

                break;
            case "examples":
                ReadExamples(c, entry);
                break;
            case "scope":
                ReadScope(c, entry);
                break;
            case "require":
                ReadRequire(c, entry);
                break;
            case "forbid":
                ReadForbid(c, entry);
                break;
            default:
                c.UnknownKey(entry, TopKeys, parent: null);
                break;
        }
    }

    private static void ReadSeverity(Context c, YamlEntry entry)
    {
        Rule rule = c.Rule;
        rule.Severity = c.Scalar(entry) ?? "warning";
        if (!Severities.Contains(rule.Severity))
        {
            c.Error(entry, $"Unknown severity '{rule.Severity}'. Use error, warning, info or hidden.");
        }
    }

    private static void ReadEnabled(Context c, YamlEntry entry)
    {
        Rule rule = c.Rule;
        string? enabled = c.Scalar(entry);
        if (enabled is "true" or "false")
        {
            rule.Enabled = enabled == "true";
        }
        else if (enabled is not null)
        {
            c.Error(entry, $"'enabled' must be true or false, not '{enabled}'.");
        }
    }

    private static void ReadHelpUrl(Context c, YamlEntry entry)
    {
        Rule rule = c.Rule;
        string? url = c.Scalar(entry);
        if (url is null)
        {
            return;
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            rule.HelpUrl = url;
        }
        else
        {
            c.Warning(entry, $"'helpUrl' must be an absolute http(s) link, e.g. https://wiki.contoso.com/{RuleIdOr(rule, "SR0001")}. The default help link is used instead.");
        }
    }

    private static void ReadExamples(Context c, YamlEntry entry)
    {
        RuleExamples examples = new();
        c.Rule.Examples = examples;
        foreach (YamlEntry child in c.Map(entry, "bad and good"))
        {
            c.Track(entry, child);
            switch (child.Key)
            {
                case "bad":
                    examples.Bad = c.Scalar(child, entry.Key);
                    break;
                case "good":
                    examples.Good = c.Scalar(child, entry.Key);
                    break;
                default:
                    c.UnknownKey(child, ExampleKeys, entry.Key);
                    break;
            }
        }
    }

    private static void ReadScope(Context c, YamlEntry entry)
    {
        RuleScope scope = new();
        c.Rule.Scope = scope;
        foreach (YamlEntry child in c.Map(entry, "include, exclude or projects"))
        {
            c.Track(entry, child);
            IList<string>? target = child.Key switch
            {
                "include" => scope.Include,
                "exclude" => scope.Exclude,
                "projects" => scope.Projects,
                _ => null,
            };
            if (target is null)
            {
                c.UnknownKey(child, ScopeKeys, entry.Key);
                continue;
            }

            foreach (string glob in c.List(child, entry.Key))
            {
                target.Add(glob);
                if (!Glob.TryParse(glob, out _, out string? why))
                {
                    c.Error(child, $"The glob '{glob}' in 'scope.{child.Key}' can't be used: {why}. "
                        + (child.Key == "projects"
                            ? "Project globs match assembly names and use * and ?, e.g. \"Contoso.Domain*\"."
                            : "File globs are relative to the folder that holds .sagaro/ and use * (any characters in a name), ** (any number of folders) and ? (one character), e.g. \"src/**\"."));
                }
            }
        }
    }

    private static void ReadRequire(Context c, YamlEntry entry)
    {
        RequireSpec require = new();
        c.Rule.Require = require;
        foreach (YamlEntry child in c.Map(entry, "on, derivesFrom, withAttribute and anyAttribute"))
        {
            c.Track(entry, child);
            switch (child.Key)
            {
                case "on":
                    require.On = c.Scalar(child, entry.Key) ?? "";
                    break;
                case "derivesFrom":
                    require.DerivesFrom = c.Scalar(child, entry.Key);
                    break;
                case "withAttribute":
                    require.WithAttribute = c.Scalar(child, entry.Key);
                    break;
                case "anyAttribute":
                    foreach (string attribute in c.List(child, entry.Key))
                    {
                        require.AnyAttribute.Add(attribute);
                    }

                    break;
                default:
                    c.UnknownKey(child, RequireKeys, entry.Key);
                    break;
            }
        }
    }

    private static void ReadForbid(Context c, YamlEntry entry)
    {
        ForbidSpec forbid = new();
        c.Rule.Forbid = forbid;
        foreach (YamlEntry child in c.Map(entry, "namespaces"))
        {
            c.Track(entry, child);
            if (child.Key == "namespaces")
            {
                foreach (string ns in c.List(child, entry.Key))
                {
                    forbid.Namespaces.Add(ns);
                }
            }
            else
            {
                c.UnknownKey(child, ForbidKeys, entry.Key);
            }
        }
    }

    private static void Validate(Context c)
    {
        Rule rule = c.Rule;
        if (string.IsNullOrWhiteSpace(rule.Id))
        {
            c.Errors.Add(new RuleLoadError(c.Path, "This rule has no id, so it can't run. Add a line like 'id: SR0001' with an unused id from SR0001 to SR4999."));
        }

        List<string> kinds = [];
        if (rule.KeyLocations.ContainsKey("match"))
        {
            kinds.Add("match");
        }

        if (rule.Require is not null)
        {
            kinds.Add("require");
        }

        if (rule.Forbid is not null)
        {
            kinds.Add("forbid");
        }

        if (kinds.Count > 1)
        {
            c.Error(rule.LocationOf(kinds[1]), $"This rule has both '{kinds[0]}' and '{kinds[1]}', but a rule checks one thing. Keep one of them and move the other into its own rule file.");
        }
        else if (kinds.Count == 0 && rule.Enabled)
        {
            // An explicit 'enabled: true' and nothing else switches an inherited rule on. Any other key would be silently
            // lost (the rule comes from the layer below), so it is an error rather than a partial override.
            rule.IsSwitchOn = rule.KeyLocations.ContainsKey("enabled") && rule.KeyLocations.Keys.All(k => k is "id" or "enabled");
            if (!rule.IsSwitchOn)
            {
                c.Error(Rule.KeyLocation.FileStart, "This rule has nothing to check. Add one of 'match' (a C# pattern), 'require' or 'forbid'. "
                    + "(To switch an inherited rule on, the file has only its 'id' and 'enabled: true'.)");
            }
        }
        else if (kinds.Count == 1 && kinds[0] == "match" && (rule.Matches.Count == 0 || rule.Matches.Any(string.IsNullOrWhiteSpace)))
        {
            c.Error(rule.LocationOf("match"), rule.Matches.Count > 1
                ? $"Pattern {rule.Matches.IndexOf(rule.Matches.First(string.IsNullOrWhiteSpace)) + 1} of 'match' is empty. Write the C# code to look for, or remove the item."
                : "'match' is empty. Write the C# code to look for, e.g. match: \"System.DateTime.Now\", or a list of patterns.");
        }

        if (rule.Require is { } require && kinds.Count == 1)
        {
            if (require.On.Length == 0)
            {
                c.Error(rule.LocationOf("require"), "'require' needs 'on: class' or 'on: method' to say what it checks.");
            }
            else if (require.On is not "class" and not "method")
            {
                c.Error(rule.LocationOf("require.on"), $"'require.on' must be class or method, not '{require.On}'.");
            }

            if (require.AnyAttribute.Count == 0)
            {
                c.Error(rule.LocationOf("require"), "'require' needs at least one attribute under 'anyAttribute': the class or method must carry one of them.");
            }
        }

        if (rule.Forbid is { Namespaces.Count: 0 } && kinds.Count == 1)
        {
            c.Error(rule.LocationOf("forbid"), "'forbid' needs at least one namespace under 'namespaces', e.g. namespaces: [Microsoft.EntityFrameworkCore].");
        }

        if (rule.Kind != RuleKind.Match)
        {
            string kind = rule.Kind == RuleKind.Require ? "require" : "forbid";
            foreach (string key in new[] { "replace", "usings" })
            {
                if (rule.KeyLocations.ContainsKey(key))
                {
                    c.Warning(rule.LocationOf(key), $"'{key}' only works with 'match', so it's ignored in a {kind} rule. Remove it.");
                }
            }
        }

        if (rule.Examples is { Bad: null, Good: null })
        {
            c.Warning(rule.LocationOf("examples"), "'examples' has neither 'bad' nor 'good', so there is nothing to test. Add a bad example (code the rule should flag) and a good one.");
        }
    }

    private static string RuleIdOr(Rule rule, string fallback) => string.IsNullOrWhiteSpace(rule.Id) ? fallback : rule.Id;

    /// <summary>Levenshtein distance, for "did you mean".</summary>
    private static int Distance(string a, string b)
    {
        int[] previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int[] current = new int[b.Length + 1];
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            previous = current;
        }

        return previous[b.Length];
    }

    private sealed class Context(string path, Rule rule)
    {
        public string Path { get; } = path;

        public Rule Rule { get; } = rule;

        public List<RuleLoadError> Errors { get; } = [];

        public void Track(YamlEntry parent, YamlEntry child) =>
            Rule.KeyLocations[parent.Key + "." + child.Key] = new Rule.KeyLocation(child.Span, child.LineSpan);

        public string? Scalar(YamlEntry entry, string? parent = null)
        {
            switch (entry.Value.Kind)
            {
                case YamlValueKind.Scalar:
                    return entry.Value.Text;
                case YamlValueKind.Empty:
                    return null;
                default:
                    Error(entry, $"'{Name(entry, parent)}' should be a single value, not a {(entry.Value.Kind == YamlValueKind.List ? "list" : "section")}.");
                    return null;
            }
        }

        public IReadOnlyList<string> List(YamlEntry entry, string? parent = null)
        {
            switch (entry.Value.Kind)
            {
                case YamlValueKind.List:
                    return entry.Value.Items;
                case YamlValueKind.Scalar:
                    return [entry.Value.Text!];
                case YamlValueKind.Empty:
                    return [];
                default:
                    Error(entry, $"'{Name(entry, parent)}' should be a list ([a, b] or '- item' lines), not a section.");
                    return [];
            }
        }

        public IReadOnlyList<YamlEntry> Map(YamlEntry entry, string expectedKeys)
        {
            if (entry.Value.Kind is YamlValueKind.Map)
            {
                return entry.Value.Entries;
            }

            if (entry.Value.Kind is not YamlValueKind.Empty)
            {
                Error(entry, $"'{entry.Key}' should be a section: put {expectedKeys} on the lines below it, indented by two spaces.");
            }

            return [];
        }

        public void UnknownKey(YamlEntry entry, IReadOnlyList<string> known, string? parent)
        {
            string name = Name(entry, parent);
            string? suggestion = known
                .Select(k => (Key: k, Distance: string.Equals(k, entry.Key, StringComparison.OrdinalIgnoreCase) ? 0 : Distance(k.ToUpperInvariant(), entry.Key.ToUpperInvariant())))
                .Where(k => k.Distance <= 2)
                .OrderBy(k => k.Distance)
                .Select(k => k.Key)
                .FirstOrDefault();
            string hint = suggestion is null
                ? $"Known keys{(parent is null ? "" : " under '" + parent + "'")}: {string.Join(", ", known)}."
                : $"Did you mean '{(parent is null ? "" : parent + ".")}{suggestion}'?";
            Warning(entry, $"Unknown key '{name}' is ignored; the rule still loads. {hint}");
        }

        public void Error(YamlEntry entry, string message) => Error(new Rule.KeyLocation(entry.Span, entry.LineSpan), message);

        public void Error(Rule.KeyLocation location, string message) =>
            Errors.Add(new RuleLoadError(Path, message, location.Span, location.LineSpan, isWarning: false));

        public void Warning(YamlEntry entry, string message) => Warning(new Rule.KeyLocation(entry.Span, entry.LineSpan), message);

        public void Warning(Rule.KeyLocation location, string message) =>
            Errors.Add(new RuleLoadError(Path, message, location.Span, location.LineSpan, isWarning: true));

        private static string Name(YamlEntry entry, string? parent) => parent is null ? entry.Key : parent + "." + entry.Key;
    }
}
