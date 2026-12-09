using System.Text.RegularExpressions;

namespace Sagaro.Rules.Package.Tests.Infrastructure;

/// <summary>One diagnostic line from MSBuild console output, e.g. <c>File.cs(5,36): warning SR0100: message [Project.csproj]</c>.</summary>
internal sealed partial record BuildDiagnostic(string File, int Line, int Column, string Severity, string Id, string Message, string Project)
{
    public static IReadOnlyList<BuildDiagnostic> Parse(string output) =>
        output.Split('\n')
            .Select(line => DiagnosticLine().Match(line.TrimEnd('\r')))
            .Where(match => match.Success)
            .Select(match => new BuildDiagnostic(
                match.Groups["file"].Value.Trim(),
                match.Groups["line"].Success ? int.Parse(match.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0,
                match.Groups["col"].Success ? int.Parse(match.Groups["col"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0,
                match.Groups["severity"].Value,
                match.Groups["id"].Value,
                match.Groups["message"].Value.Trim(),
                System.IO.Path.GetFileNameWithoutExtension(match.Groups["project"].Value.Trim())))
            .Distinct()
            .ToList();

    [GeneratedRegex(@"^\s*(?<file>.*?)(\((?<line>\d+),(?<col>\d+)\))?\s*:\s*(?<severity>warning|error) (?<id>[A-Z]+\d+)\s*:\s*(?<message>.*)\[(?<project>[^\[\]]+)\]\s*$")]
    private static partial Regex DiagnosticLine();
}
