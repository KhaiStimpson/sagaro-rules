using System.ComponentModel;
using System.Diagnostics;

namespace Sagaro.Rules.Cli.Git;

/// <summary>Runs a tool (git, gh) and captures its output; never throws for a missing tool (exit code -1). Cancelling stops the tool.</summary>
internal static class ProcessRunner
{
    /// <summary>How long the output may take to end once the tool has exited (a child of it may still hold it open).</summary>
    private static readonly TimeSpan OutputGrace = TimeSpan.FromSeconds(5);

    public static async Task<ProcessResult> RunAsync(string fileName, IEnumerable<string> arguments, string workingDirectory, CancellationToken cancellationToken)
    {
        try
        {
            using Process process = Start(fileName, arguments, workingDirectory);
            Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
            try
            {
                await process.WaitForExitAsync(cancellationToken);
                return new ProcessResult(process.ExitCode, await output, await error);
            }
            catch (OperationCanceledException)
            {
                Stop(process);
                throw;
            }
        }
        catch (Win32Exception e)
        {
            return NotStarted(fileName, e);
        }
    }

    /// <summary>
    /// As <see cref="RunAsync"/>, for callers that can't await; null when the tool didn't finish within
    /// <paramref name="timeout"/> (it is then killed). The output is read without blocking, so the timeout holds even if
    /// the tool never closes it.
    /// </summary>
    public static ProcessResult? Run(string fileName, IEnumerable<string> arguments, string workingDirectory, TimeSpan timeout)
    {
        try
        {
            using Process process = Start(fileName, arguments, workingDirectory);
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeout))
            {
                Stop(process);
                return null;
            }

#pragma warning disable SR5011 // For callers that can't await: each Wait has a time limit, and Result is only read once its task has finished.
            return output.Wait(OutputGrace) && error.Wait(OutputGrace) ? new ProcessResult(process.ExitCode, output.Result, error.Result) : null;
#pragma warning restore SR5011
        }
        catch (Win32Exception e)
        {
            return NotStarted(fileName, e);
        }
    }

    public static Task<ProcessResult> GitAsync(string workingDirectory, CancellationToken cancellationToken, params string[] arguments) =>
        RunAsync("git", arguments, workingDirectory, cancellationToken);

    /// <summary>origin's default branch as <c>origin/&lt;name&gt;</c>; <c>origin/main</c> when git doesn't know it.</summary>
    public static async Task<string> DefaultBranchAsync(string workingDirectory, CancellationToken cancellationToken)
    {
        ProcessResult head = await GitAsync(workingDirectory, cancellationToken, "symbolic-ref", "--short", "refs/remotes/origin/HEAD");
        return head.Succeeded ? head.Output.Trim() : "origin/main";
    }

    private static Process Start(string fileName, IEnumerable<string> arguments, string workingDirectory)
    {
        ProcessStartInfo start = new(fileName) { WorkingDirectory = workingDirectory, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Process process = Process.Start(start)!;

        // Never share our stdin (in mcp and serve it is the protocol stream): the tool gets an empty one. With ours, Git
        // for Windows didn't exit for minutes, holding up the workspace load.
        process.StandardInput.Close();
        return process;
    }

    /// <summary>Kills the tool and its children, and waits for it to be gone so the caller can clean up files it had open.</summary>
    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (AggregateException)
        {
            // A child refused to die. The caller still has to hear about the cancellation or timeout, not about this.
        }

        process.WaitForExit(OutputGrace);
    }

    private static ProcessResult NotStarted(string fileName, Win32Exception e) => new(-1, "", $"{fileName} couldn't be started: {e.Message}");
}

internal sealed record ProcessResult(int ExitCode, string Output, string Error)
{
    public bool Succeeded => ExitCode == 0;

    public string Message => (Error.Length > 0 ? Error : Output).Trim();
}
