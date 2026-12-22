namespace Sagaro.Rules.Package.Tests.Infrastructure;

/// <summary>
/// A temp copy of samples/RulePack: the pack's source and <c>consumer/</c>, a repo that gets the pack by PackageReference.
/// Builds it and runs the real CLI in it, without the developer's own rule store: each has a <c>.git</c> folder, because
/// without one the search for a <c>.sagaro</c> root climbs from the temp folder to <c>~/.sagaro</c>. Deleted with <see cref="PackageFixture"/>.
/// </summary>
internal sealed class RulePackRepo(string root, string sagaroVersion, string packVersion)
{
    private const string Solution = "PackConsumer.slnx";

    private readonly Dictionary<string, string?> _environment = new()
    {
        // MSBuild reads these as properties, in the build and in the CLI's project load alike.
        ["SagaroRulesVersion"] = sagaroVersion,
        ["SamplePackVersion"] = packVersion,
        ["SAGARO_NO_STORE"] = "1",
        ["SAGARO_HOME"] = Path.Combine(root, "no-store"),
    };

    /// <summary>Where the consumer's baselines are written.</summary>
    public string Baselines => Path.Combine(Consumer, ".sagaro", "baseline");

    public string PackSource => Path.Combine(root, "Contoso.Rules.Sample");

    private string Consumer => Path.Combine(root, "consumer");

    /// <summary>Leaves only the two package references: no <c>.sagaro</c> folder anywhere.</summary>
    public RulePackRepo WithoutOwnRules()
    {
        foreach (string folder in Directory.GetDirectories(Consumer, ".sagaro", SearchOption.AllDirectories))
        {
            Directory.Delete(folder, recursive: true);
        }

        return this;
    }

    public RulePackRepo WithFile(string relativePath, string content)
    {
        string path = Path.Combine(Consumer, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return this;
    }

    /// <summary>What <c>dotnet build</c> of the consumer reports, as <c>Refunds.cs(5,41) SR8902: message</c>, sorted.</summary>
    public async Task<string[]> BuildAsync()
    {
        ProcessResult result = await ChildProcess.DotNetAsync(Consumer, _environment, ["build", Solution, "--no-incremental", "--disable-build-servers", "-tl:off", "-clp:NoSummary"]);
        result.ExitCode.ShouldBe(0, result.Output);
        return Describe(BuildDiagnostic.Parse(result.Output));
    }

    /// <summary>What <c>sagaro-rules check</c> reports for the consumer, in the same form.</summary>
    public async Task<string[]> CheckAsync()
    {
        string output = await SagaroAsync(Consumer, "check", Solution);

        // The CLI prints the compiler's format, without the project the build puts at the end.
        return Describe(BuildDiagnostic.Parse(string.Join('\n', output.Split('\n').Select(l => l.TrimEnd('\r') + " [check.csproj]"))));
    }

    public Task<string> SagaroInConsumerAsync(params string[] arguments) => SagaroAsync(Consumer, arguments);

    public async Task<string> SagaroAsync(string directory, params string[] arguments)
    {
        ProcessResult result = await ChildProcess.DotNetAsync(directory, _environment, [RepoPaths.Cli, .. arguments]);
        result.ExitCode.ShouldBeInRange(0, 1, result.Output);
        return result.Output;
    }

    public async Task RestorePackSourceAsync()
    {
        ProcessResult result = await ChildProcess.DotNetAsync(PackSource, _environment, ["restore"]);
        result.ExitCode.ShouldBe(0, result.Output);
    }

    /// <summary>The build adds the help link after the message; the CLI doesn't.</summary>
    private static string[] Describe(IEnumerable<BuildDiagnostic> diagnostics) =>
        [.. diagnostics.Select(d => $"{Path.GetFileName(d.File)}({d.Line},{d.Column}) {d.Id}: {d.Message.Split(" (https://")[0]}").Distinct().Order(StringComparer.Ordinal)];
}
