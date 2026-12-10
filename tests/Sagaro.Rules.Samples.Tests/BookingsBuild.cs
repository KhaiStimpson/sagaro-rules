using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Sagaro.Rules.Samples.Tests;

[assembly: AssemblyFixture(typeof(BookingsBuild))]

namespace Sagaro.Rules.Samples.Tests;

/// <summary>One Sagaro diagnostic from a project's SARIF log. <see cref="File"/> is relative to samples/Bookings, with forward slashes.</summary>
public sealed record SampleDiagnostic(string Id, string Level, string File, int Line);

/// <summary>
/// Builds samples/Bookings once per test run with <c>-p:BookingsVerify=true</c>: the planted errors are turned down to
/// warnings so every project compiles, and each project writes its diagnostics (info level included) to obj/sagaro.sarif.
/// </summary>
public sealed class BookingsBuild
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    private readonly Lazy<Task<BuildOutcome>> _outcome = new(BuildAsync);

    public static string SampleRoot { get; } = RepoFiles.PathOf("samples/Bookings");

    public Task<BuildOutcome> OutcomeAsync() => _outcome.Value;

    private static async Task<BuildOutcome> BuildAsync()
    {
        foreach (string stale in Directory.GetFiles(SampleRoot, "sagaro.sarif", SearchOption.AllDirectories))
        {
            File.Delete(stale);
        }

        (int exitCode, string output) = await RunDotNetAsync(SampleRoot, "build", "Bookings.slnx", "-p:BookingsVerify=true", "--no-incremental");
        List<SampleDiagnostic> diagnostics = [];
        foreach (string sarif in Directory.GetFiles(SampleRoot, "sagaro.sarif", SearchOption.AllDirectories))
        {
            diagnostics.AddRange(ReadSarif(sarif));
        }

        return new BuildOutcome(exitCode, output, [.. diagnostics.Distinct().OrderBy(d => d.Id, StringComparer.Ordinal).ThenBy(d => d.File, StringComparer.Ordinal).ThenBy(d => d.Line)]);
    }

    private static IEnumerable<SampleDiagnostic> ReadSarif(string path)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        foreach (JsonElement result in document.RootElement.GetProperty("runs")[0].GetProperty("results").EnumerateArray())
        {
            string id = result.GetProperty("ruleId").GetString() ?? "";
            if (!id.StartsWith("SR", StringComparison.Ordinal))
            {
                continue;
            }

            JsonElement location = result.GetProperty("locations")[0].GetProperty("physicalLocation");
            string uri = location.GetProperty("artifactLocation").GetProperty("uri").GetString() ?? "";
            string file = Path.GetRelativePath(SampleRoot, new Uri(uri).LocalPath).Replace('\\', '/');
            int line = location.GetProperty("region").GetProperty("startLine").GetInt32();
            string level = result.TryGetProperty("level", out JsonElement l) ? l.GetString() ?? "warning" : "warning";
            yield return new SampleDiagnostic(id, level, file, line);
        }
    }

    private static async Task<(int ExitCode, string Output)> RunDotNetAsync(string workingDirectory, params string[] arguments)
    {
        string executable = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";
        ProcessStartInfo startInfo = new(executable)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        // `dotnet test` runs inside MSBuild; its MSBUILD* variables would leak into the child build.
        foreach (string key in startInfo.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            startInfo.Environment.Remove(key);
        }

        startInfo.Environment["DOTNET_NOLOGO"] = "1";

        // The pinned diagnostics are the repo's rules only: never the developer's own user store (~/.sagaro).
        startInfo.Environment["SAGARO_NO_STORE"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

        StringBuilder output = new();
        Lock gate = new();
        using Process process = new() { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => Append(e.Data);
        process.ErrorDataReceived += (_, e) => Append(e.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using CancellationTokenSource timeout = new(Timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"dotnet {string.Join(' ', arguments)} took longer than {Timeout}.\n{output}");
        }

        process.WaitForExit();
        return (process.ExitCode, output.ToString());

        void Append(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (gate)
            {
                output.AppendLine(line);
            }
        }
    }
}

public sealed record BuildOutcome(int ExitCode, string Output, IReadOnlyList<SampleDiagnostic> Diagnostics);
