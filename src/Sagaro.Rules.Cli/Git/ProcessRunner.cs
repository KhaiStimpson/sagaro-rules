using System.Diagnostics;

namespace Sagaro.Rules.Cli.Git;

/// <summary>Runs a tool (git, gh) and captures its output; never throws for a missing tool (exit code -1).</summary>
internal static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(string fileName, IEnumerable<string> arguments, string workingDirectory, CancellationToken cancellationToken)
    {
        ProcessStartInfo start = new(fileName) { WorkingDirectory = workingDirectory, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using Process process = Process.Start(start)!;

            // Never share our stdin (in mcp and serve it is the protocol stream): the tool gets an empty one.
            process.StandardInput.Close();
            Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return new ProcessResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return new ProcessResult(-1, "", $"{fileName} couldn't be started: {e.Message}");
        }
    }

    public static Task<ProcessResult> GitAsync(string workingDirectory, CancellationToken cancellationToken, params string[] arguments) =>
        RunAsync("git", arguments, workingDirectory, cancellationToken);
}

internal sealed record ProcessResult(int ExitCode, string Output, string Error)
{
    public bool Succeeded => ExitCode == 0;

    public string Message => (Error.Length > 0 ? Error : Output).Trim();
}
