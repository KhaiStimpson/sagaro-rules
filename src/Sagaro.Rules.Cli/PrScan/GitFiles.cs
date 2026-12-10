using System.Diagnostics;

namespace Sagaro.Rules.Cli.PrScan;

/// <summary><c>git show &lt;commit&gt;:&lt;path&gt;</c> in a repo; null when git, the commit or the file isn't there.</summary>
internal sealed class GitFiles(string repository)
{
    private readonly Dictionary<string, string?> _cache = new(StringComparer.Ordinal);

    public string? FileAt(string commit, string path)
    {
        string key = commit + ":" + path.Replace('\\', '/');
        if (_cache.TryGetValue(key, out string? cached))
        {
            return cached;
        }

        string? text = Show(key);
        _cache[key] = text;
        return text;
    }

    private string? Show(string spec)
    {
        try
        {
            ProcessStartInfo start = new("git") { WorkingDirectory = repository, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            start.ArgumentList.Add("show");
            start.ArgumentList.Add(spec);
            using Process process = Process.Start(start)!;
            process.StandardInput.Close(); // never share our stdin: in mcp it is the protocol stream (see ProcessRunner)
            Task<string> error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            _ = error.Result;
            return process.ExitCode == 0 ? output : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
