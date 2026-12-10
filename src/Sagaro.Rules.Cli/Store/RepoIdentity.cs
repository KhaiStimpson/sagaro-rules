using System.Collections.Concurrent;
using System.Diagnostics;
using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Cli.Store;

/// <summary>
/// Which repo a folder is in, as the store sees it (docs/store.md, "Repo key"): the folder that holds <c>.git</c>
/// (else the fallback the caller gives, usually the Sagaro root or the solution folder), and its key.
/// </summary>
internal sealed record RepoIdentity(string Root, string Key, string? RemoteUrl, bool IsGitRepo)
{
    private static readonly ConcurrentDictionary<string, RepoIdentity> Cache = new(StringComparer.OrdinalIgnoreCase);

    public string Name => RepoKey.NameOf(Key);

    /// <summary>The repo <paramref name="directory"/> is in; <paramref name="fallbackRoot"/> when it isn't in a git repo.</summary>
    public static RepoIdentity Resolve(string directory, string? fallbackRoot = null)
    {
        string? gitRoot = FindGitRoot(directory);
        string root = Path.GetFullPath(gitRoot ?? fallbackRoot ?? directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string cacheKey = root + "|" + (gitRoot is not null);
        if (Cache.TryGetValue(cacheKey, out RepoIdentity? known))
        {
            return known;
        }

        (string? url, bool answered) = gitRoot is null ? (null, true) : OriginUrl(root);
        RepoIdentity identity = new(root, RepoKey.FromRemoteUrl(url) ?? RepoKey.ForLocalPath(root), url, gitRoot is not null);

        // A git that didn't answer in time (a busy machine) isn't "no remote": don't remember that answer.
        return answered ? Cache.GetOrAdd(cacheKey, identity) : identity;
    }

    /// <summary>The nearest folder at or above <paramref name="directory"/> that holds <c>.git</c> (a folder, or a file in a worktree).</summary>
    public static string? FindGitRoot(string directory)
    {
        for (DirectoryInfo? dir = new(Path.GetFullPath(directory)); dir is not null; dir = dir.Parent)
        {
            string git = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git))
            {
                return dir.FullName;
            }
        }

        return null;
    }

    /// <summary>The origin URL (null when there is none), and whether git answered at all.</summary>
    private static (string? Url, bool Answered) OriginUrl(string root)
    {
        try
        {
            // stdin is redirected and closed: otherwise git inherits ours, which under `serve` is the JSON-RPC pipe, and
            // Git for Windows then didn't exit for minutes, holding up the workspace load. The output is read without
            // blocking, so the timeout holds even if git never closes it.
            ProcessStartInfo start = new("git") { WorkingDirectory = root, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string argument in new[] { "config", "--get", "remote.origin.url" })
            {
                start.ArgumentList.Add(argument);
            }

            using Process? process = Process.Start(start);
            if (process is null)
            {
                return (null, false);
            }

            process.StandardInput.Close();
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30_000))
            {
                process.Kill(entireProcessTree: true);
                return (null, false);
            }

            bool read = output.Wait(5_000) && error.Wait(5_000);
            return (process.ExitCode == 0 && read ? output.Result.Trim() : null, read);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return (null, true); // no git on PATH: key by path
        }
    }
}
