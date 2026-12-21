using System.Diagnostics;
using System.Text;

namespace Sagaro.Rules.Testing;

/// <summary>What a child process printed (stdout and stderr, as they came) and how it ended.</summary>
public sealed record ProcessResult(int ExitCode, string Output);

/// <summary>Runs dotnet and git for tests, cut off from the MSBuild that launched them and from the developer's own user store.</summary>
public static class ChildProcess
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    private static readonly string DotNetHost = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    public static Task<ProcessResult> DotNetAsync(string workingDirectory, params string[] arguments) =>
        DotNetAsync(workingDirectory, new Dictionary<string, string?>(), arguments);

    /// <summary>As above with extra environment variables (null removes one), e.g. SAGARO_HOME for a test's own store.</summary>
    public static Task<ProcessResult> DotNetAsync(string workingDirectory, IReadOnlyDictionary<string, string?> environment, params string[] arguments) =>
        RunAsync(DotNetHost, workingDirectory, environment, arguments);

    public static Task<ProcessResult> GitAsync(string workingDirectory, params string[] arguments) =>
        RunAsync("git", workingDirectory, new Dictionary<string, string?>(), arguments);

    private static async Task<ProcessResult> RunAsync(string executable, string workingDirectory, IReadOnlyDictionary<string, string?> environment, string[] arguments)
    {
        ProcessStartInfo start = new(executable, arguments)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        // `dotnet test` runs inside MSBuild; its MSBUILD* variables would leak into the child build.
        foreach (string key in start.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(key);
        }

        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";

        // Never the developer's own user store (~/.sagaro): a test that wants one passes SAGARO_HOME.
        start.Environment["SAGARO_HOME"] = Path.Combine(Path.GetTempPath(), "sagaro-no-store-" + Guid.NewGuid().ToString("N"));
        start.Environment.Remove("SAGARO_NO_STORE");
        foreach ((string key, string? value) in environment)
        {
            if (value is null)
            {
                start.Environment.Remove(key);
            }
            else
            {
                start.Environment[key] = value;
            }
        }

        StringBuilder output = new();
        using Process process = new() { StartInfo = start };
        process.OutputDataReceived += (_, e) => Append(e.Data);
        process.ErrorDataReceived += (_, e) => Append(e.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using CancellationTokenSource timeout = new(Timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{executable} {string.Join(' ', arguments)} took longer than {Timeout}.\n{output}");
        }

        return new ProcessResult(process.ExitCode, output.ToString());

        void Append(string? line)
        {
            if (line is not null)
            {
                lock (output)
                {
                    output.AppendLine(line);
                }
            }
        }
    }
}
