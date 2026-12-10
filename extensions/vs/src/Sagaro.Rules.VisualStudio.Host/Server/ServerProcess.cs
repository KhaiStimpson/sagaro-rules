using System.Diagnostics;
using System.Text;

namespace Sagaro.Rules.VisualStudio.Host.Server;

/// <summary>A running server: its stdio streams and its exit.</summary>
public interface IServerProcess : IDisposable
{
    /// <summary>Writes to the server's stdin.</summary>
    Stream Input { get; }

    /// <summary>Reads the server's stdout.</summary>
    Stream Output { get; }

    /// <summary>Completes with the exit code when the process ends.</summary>
    Task<int> Exited { get; }

    void Kill();
}

/// <summary>Starts server processes. The tests substitute an in-memory server.</summary>
public interface IServerLauncher
{
    /// <param name="spec">What to run.</param>
    /// <param name="onStderrLine">Each line the server writes to stderr (its log), on a background thread.</param>
    IServerProcess Start(ServerLaunchSpec spec, Action<string> onStderrLine);
}

/// <summary>Runs the real <c>sagaro-rules serve</c> process with redirected stdio and no window.</summary>
public sealed class ProcessServerLauncher : IServerLauncher
{
    public IServerProcess Start(ServerLaunchSpec spec, Action<string> onStderrLine)
    {
        AvoidStdinByteOrderMark();
        ProcessStartInfo startInfo = new(spec.FileName, spec.CommandLineArguments)
        {
            WorkingDirectory = spec.WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (KeyValuePair<string, string> variable in spec.Environment)
        {
            startInfo.EnvironmentVariables[variable.Key] = variable.Value;
        }

        Process process = new() { StartInfo = startInfo, EnableRaisingEvents = true };
        TaskCompletionSource<int> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        process.Exited += (_, _) => exited.TrySetResult(SafeExitCode(process));
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                onStderrLine(e.Data);
            }
        };

        process.Start();
        ChildProcessJob.Assign(process);
        process.BeginErrorReadLine();
        if (process.HasExited)
        {
            exited.TrySetResult(SafeExitCode(process));
        }

        return new RunningProcess(process, exited.Task);
    }

    /// <summary>
    /// .NET Framework's <c>Process.Start</c> wraps the child's stdin in a <c>StreamWriter</c> using
    /// <c>Console.InputEncoding</c> and flushes it at once, so with a UTF-8 console code page (65001) the server's first
    /// stdin bytes are a UTF-8 BOM, which breaks the <c>Content-Length</c> framing and the server exits. Visual Studio has
    /// no console (the default encoding has no BOM); hosts with a UTF-8 console (the test runner) get the same code page
    /// without the BOM. The extension never writes through that <c>StreamWriter</c>, only its base stream.
    /// </summary>
    private static void AvoidStdinByteOrderMark()
    {
        try
        {
            Encoding input = Console.InputEncoding;
            if (input.CodePage == Encoding.UTF8.CodePage && input.GetPreamble().Length > 0)
            {
                Console.InputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            }
        }
        catch (IOException)
        {
            // No console to configure.
        }
    }

    private static int SafeExitCode(Process process)
    {
        try
        {
            return process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            return -1;
        }
    }

    private sealed class RunningProcess(Process process, Task<int> exited) : IServerProcess
    {
        public Stream Input => process.StandardInput.BaseStream;

        public Stream Output => process.StandardOutput.BaseStream;

        public Task<int> Exited => exited;

        public void Kill()
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Exiting or access denied: nothing more to do.
            }
        }

        public void Dispose() => process.Dispose();
    }
}
