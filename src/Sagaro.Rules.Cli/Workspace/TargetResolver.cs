namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// Turns the command's path argument into the solution or project to load: a <c>.sln</c>, <c>.slnx</c>, <c>.slnf</c> or
/// <c>.csproj</c> as given, or a folder (default: the current one) holding exactly one solution, else exactly one project.
/// </summary>
internal static class TargetResolver
{
    private static readonly string[] SolutionExtensions = [".sln", ".slnx", ".slnf"];

    public static TargetResolution Resolve(string? input, string currentDirectory)
    {
        string path = Path.GetFullPath(string.IsNullOrWhiteSpace(input) ? currentDirectory : Path.Combine(currentDirectory, input));
        if (File.Exists(path))
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            return SolutionExtensions.Contains(extension) || extension == ".csproj"
                ? TargetResolution.Found(path)
                : TargetResolution.Failure($"{Path.GetFileName(path)} isn't a solution or project. Give a .sln, .slnx, .slnf or .csproj file, or a folder that holds one.");
        }

        if (!Directory.Exists(path))
        {
            return TargetResolution.Failure($"{path} doesn't exist. Give a .sln, .slnx, .slnf or .csproj file, or a folder that holds one.");
        }

        List<string> solutions = [.. SolutionExtensions.SelectMany(e => Directory.GetFiles(path, "*" + e)).Where(f => SolutionExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
        if (solutions.Count == 1)
        {
            return TargetResolution.Found(solutions[0]);
        }

        if (solutions.Count > 1)
        {
            return TargetResolution.Failure($"{path} holds {solutions.Count} solutions ({string.Join(", ", solutions.Select(Path.GetFileName))}). Say which one, e.g. sagaro-rules test {Path.GetFileName(solutions[0])}.");
        }

        List<string> projects = [.. Directory.GetFiles(path, "*.csproj").Order(StringComparer.OrdinalIgnoreCase)];
        return projects.Count switch
        {
            1 => TargetResolution.Found(projects[0]),
            0 => TargetResolution.Failure($"There's no solution or project in {path}. Run sagaro-rules in the folder that holds your .sln, or give its path."),
            _ => TargetResolution.Failure($"{path} holds {projects.Count} projects and no solution. Say which one, e.g. sagaro-rules test {Path.GetFileName(projects[0])}."),
        };
    }
}
