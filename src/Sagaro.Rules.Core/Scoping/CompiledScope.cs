using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Scoping;

/// <summary>
/// A rule's <c>scope</c>, ready to test files and projects against. File globs are relative to the rule's
/// <see cref="Rule.BaseDirectory"/>; a file outside that folder is never included by an <c>include</c> glob.
/// </summary>
public sealed class CompiledScope
{
    private readonly string _baseDirectory;
    private readonly List<Glob> _include;
    private readonly List<Glob> _exclude;
    private readonly List<Glob> _projects;

    private CompiledScope(string baseDirectory, List<Glob> include, List<Glob> exclude, List<Glob> projects)
    {
        _baseDirectory = baseDirectory;
        _include = include;
        _exclude = exclude;
        _projects = projects;
    }

    public static CompiledScope Everywhere { get; } = new("", [], [], []);

    /// <summary>Compiles the rule's scope. Globs that don't parse are skipped (the parser has already reported them).</summary>
    public static CompiledScope Create(Rule rule)
    {
        if (rule.Scope is not { IsEmpty: false } scope)
        {
            return Everywhere;
        }

        return new CompiledScope(rule.BaseDirectory, Compile(scope.Include), Compile(scope.Exclude), Compile(scope.Projects));
    }

    /// <summary>True when the rule runs on <paramref name="filePath"/> in the project <paramref name="assemblyName"/>.</summary>
    public bool AppliesTo(string? filePath, string? assemblyName) => AppliesToProject(assemblyName) && AppliesToFile(filePath);

    public bool AppliesToProject(string? assemblyName) =>
        _projects.Count == 0 || (assemblyName is not null && _projects.Any(g => g.IsMatch(assemblyName)));

    public bool AppliesToFile(string? filePath)
    {
        if (_include.Count == 0 && _exclude.Count == 0)
        {
            return true;
        }

        string? relative = string.IsNullOrEmpty(filePath) ? null : RulePaths.RelativeTo(_baseDirectory, filePath!);
        if (_include.Count > 0 && (relative is null || !_include.Any(g => g.IsMatch(relative))))
        {
            return false;
        }

        return relative is null || !_exclude.Any(g => g.IsMatch(relative));
    }

    private static List<Glob> Compile(IEnumerable<string> patterns)
    {
        List<Glob> globs = [];
        foreach (string pattern in patterns)
        {
            if (Glob.TryParse(pattern, out Glob? glob, out _))
            {
                globs.Add(glob!);
            }
        }

        return globs;
    }
}
