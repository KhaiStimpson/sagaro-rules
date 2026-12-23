namespace Sagaro.Rules.Package.Tests.Infrastructure;

/// <summary>
/// A temp copy of a sample repo that gets a pack by PackageReference: samples/EssentialsConsumer, or samples/RulePack's
/// <c>consumer/</c> next to the pack's source. Builds it and runs the real CLI in it, without the developer's own rule store. Each has a <c>.git</c> folder, so
/// the search for a <c>.sagaro</c> root never leaves it. Deleted with <see cref="PackageFixture"/>.
/// </summary>
internal sealed class RulePackRepo(string root, string consumer, string solution, string sagaroVersion, string packVersion)
{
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

    private string Consumer { get; } = Path.GetFullPath(Path.Combine(root, consumer));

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

    /// <summary>Changes a file that has <paramref name="old"/> once.</summary>
    public RulePackRepo WithEdit(string relativePath, string old, string @new)
    {
        string text = File.ReadAllText(Path.Combine(Consumer, relativePath));
        text.Split(old).Length.ShouldBe(2, relativePath);
        return WithFile(relativePath, text.Replace(old, @new, StringComparison.Ordinal));
    }

    /// <summary>An ordinary <c>dotnet build</c>, which skips what is up to date and may fail.</summary>
    public async Task<ConsumerBuild> BuildIncrementallyAsync()
    {
        ProcessResult result = await ChildProcess.DotNetAsync(Consumer, _environment, ["build", solution, "--disable-build-servers", "-tl:off", "-clp:NoSummary"]);
        return new ConsumerBuild(result, BuildDiagnostic.Parse(result.Output));
    }

    /// <summary>What <c>dotnet build</c> of the consumer reports, as <c>Refunds.cs(5,41) SR8902: message</c>, sorted.</summary>
    public async Task<string[]> BuildAsync()
    {
        ProcessResult result = await ChildProcess.DotNetAsync(Consumer, _environment, ["build", solution, "--no-incremental", "--disable-build-servers", "-tl:off", "-clp:NoSummary"]);
        result.ExitCode.ShouldBe(0, result.Output);
        return Describe(BuildDiagnostic.Parse(result.Output));
    }

    /// <summary>What <c>sagaro-rules check</c> reports for the consumer, in the same form.</summary>
    public async Task<string[]> CheckAsync()
    {
        string output = await SagaroAsync(Consumer, "check", solution);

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
