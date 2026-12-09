namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>Runs <c>sagaro-rules</c> in-process, as if typed in a folder, capturing what it prints.</summary>
internal static class SagaroCli
{
    public static async Task<CliResult> RunAsync(string currentDirectory, params string[] args)
    {
        StringWriter output = new();
        StringWriter error = new();
        int exitCode = await CliApp.RunAsync(args, new CliEnvironment(output, error, currentDirectory), TestContext.Current.CancellationToken);
        return new CliResult(exitCode, output.ToString().Replace("\r\n", "\n", StringComparison.Ordinal), error.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
