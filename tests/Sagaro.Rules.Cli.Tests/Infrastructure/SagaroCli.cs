namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>Runs <c>sagaro-rules</c> in-process, as if typed in a folder, capturing what it prints.</summary>
internal static class SagaroCli
{
    public static Task<CliResult> RunAsync(string currentDirectory, params string[] args) => RunWithStoreAsync(currentDirectory, storeHome: null, args);

    /// <summary>As <see cref="RunAsync"/>, reading the user store at <paramref name="storeHome"/> (null: no store, as in every other test).</summary>
    public static Task<CliResult> RunWithStoreAsync(string currentDirectory, string? storeHome, params string[] args) =>
        RunWithAsync(new CliEnvironment(new StringWriter(), new StringWriter(), currentDirectory, storeHome: storeHome), args);

    /// <summary>Runs with an environment the test built (e.g. a fake for <c>promote --pr</c>); its writers must be StringWriters.</summary>
    public static async Task<CliResult> RunWithAsync(CliEnvironment env, params string[] args)
    {
        StringWriter output = (StringWriter)env.Output;
        StringWriter error = (StringWriter)env.Error;
        int exitCode = await CliApp.RunAsync(args, env, TestContext.Current.CancellationToken);
        return new CliResult(exitCode, output.ToString().Replace("\r\n", "\n", StringComparison.Ordinal), error.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
