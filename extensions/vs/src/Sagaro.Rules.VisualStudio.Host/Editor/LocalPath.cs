namespace Sagaro.Rules.VisualStudio.Host.Editor;

/// <summary>Turns the paths the server and the UI send into local Windows paths for VS.</summary>
public static class LocalPath
{
    /// <summary>
    /// Accepts an absolute path (either slash) or a <c>file://</c> URI (including VS Code's <c>file:///c%3A/...</c>) and
    /// returns a full Windows path. Null for anything else (relative paths, other URI schemes).
    /// </summary>
    public static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string candidate = path!.Trim();
        if (candidate.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            // VS Code style URIs escape the drive colon (file:///c%3A/...), which Uri won't read as a drive.
            if (!Uri.TryCreate(Uri.UnescapeDataString(candidate), UriKind.Absolute, out Uri? uri) || !uri.IsFile)
            {
                return null;
            }

            candidate = uri.LocalPath;
        }

        candidate = candidate.Replace('/', '\\');
        if (candidate.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathRooted(candidate) || IsDriveRelative(candidate))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(candidate);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>"C:foo" and "\foo" are rooted but not absolute.</summary>
    private static bool IsDriveRelative(string path) =>
        (path.Length >= 2 && path[1] == ':' && (path.Length == 2 || path[2] != '\\'))
        || (path.StartsWith("\\", StringComparison.Ordinal) && !path.StartsWith("\\\\", StringComparison.Ordinal));

    /// <summary>Case-insensitive path equality, after normalizing.</summary>
    public static bool AreSame(string? left, string? right)
    {
        string? a = Normalize(left);
        string? b = Normalize(right);
        return a is not null && b is not null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }
}
