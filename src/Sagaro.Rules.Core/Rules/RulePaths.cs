namespace Sagaro.Rules.Core.Rules;

/// <summary>Path helpers shared by the loader and scope matching. Paths may use either slash.</summary>
public static class RulePaths
{
    private const string RulesFolder = ".sagaro/rules/";

    /// <summary>
    /// The folder that holds the <c>.sagaro</c> folder a rule file lives in (forward slashes, no trailing slash):
    /// <c>C:/repo/src/App/.sagaro/rules/SR0001.yaml</c> → <c>C:/repo/src/App</c>. Empty for a relative <c>.sagaro/rules/x.yaml</c>.
    /// </summary>
    public static string BaseDirectoryOf(string ruleFilePath)
    {
        string p = Normalize(ruleFilePath);
        if (p.StartsWith(RulesFolder, StringComparison.OrdinalIgnoreCase))
        {
            return "";
        }

        int i = p.LastIndexOf("/" + RulesFolder, StringComparison.OrdinalIgnoreCase);
        return i >= 0 ? p.Substring(0, i) : Normalize(System.IO.Path.GetDirectoryName(ruleFilePath) ?? "");
    }

    /// <summary>
    /// <paramref name="filePath"/> relative to <paramref name="baseDirectory"/> with forward slashes, or null when it isn't under it.
    /// An empty base means the path is already relative to it.
    /// </summary>
    public static string? RelativeTo(string baseDirectory, string filePath)
    {
        string file = Normalize(filePath);
        string root = Normalize(baseDirectory).TrimEnd('/');
        if (root.Length == 0)
        {
            return file.TrimStart('/');
        }

        return file.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase) ? file.Substring(root.Length + 1) : null;
    }

    /// <summary>The path with forward slashes, relative to <paramref name="relativeTo"/> when it is under it.</summary>
    public static string DisplayPath(string path, string? relativeTo)
    {
        string p = path.Replace('\\', '/');
        if (string.IsNullOrEmpty(relativeTo))
        {
            return p;
        }

        string root = relativeTo!.Replace('\\', '/').TrimEnd('/') + "/";
        return p.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? p.Substring(root.Length) : p;
    }

    /// <summary>
    /// A store file's path from the store folder on (<c>global/rules/SR4001-x.yaml</c>,
    /// <c>repos/github.com/o/r/rules/SR4001-x.yaml</c>); the file name when it isn't laid out like the store.
    /// </summary>
    public static string StoreDisplayPath(string path)
    {
        string p = Normalize(path);
        int global = p.LastIndexOf("/global/rules/", StringComparison.OrdinalIgnoreCase);
        if (global >= 0)
        {
            return p.Substring(global + 1);
        }

        int repos = p.LastIndexOf("/repos/", StringComparison.OrdinalIgnoreCase);
        return repos >= 0 && p.IndexOf("/rules/", repos, StringComparison.OrdinalIgnoreCase) > repos ? p.Substring(repos + 1) : FileName(path);
    }

    /// <summary>The file name after the last <c>/</c> or <c>\</c>, whatever OS the path came from.</summary>
    public static string FileName(string path)
    {
        int i = path.LastIndexOfAny(['/', '\\']);
        return i >= 0 ? path.Substring(i + 1) : path;
    }

    /// <summary><see cref="FileName"/> without its extension.</summary>
    public static string FileNameWithoutExtension(string path)
    {
        string name = FileName(path);
        int dot = name.LastIndexOf('.');
        return dot > 0 ? name.Substring(0, dot) : name;
    }

    /// <summary>Forward slashes, and no leading <c>./</c>.</summary>
    public static string Normalize(string path)
    {
        string p = path.Replace('\\', '/');
        while (p.StartsWith("./", StringComparison.Ordinal))
        {
            p = p.Substring(2);
        }

        return p;
    }

    /// <summary>
    /// <see cref="Normalize"/>, with <c>.</c> and <c>..</c> resolved: the compiler names a linked file by the path in the
    /// project file (<c>C:\repo\src\App\..\Shared\Code.cs</c>). Text only, so it works for a path from another OS.
    /// </summary>
    public static string WithoutDotSegments(string path)
    {
        string p = Normalize(path);
        if (p.IndexOf("/./", StringComparison.Ordinal) < 0 && p.IndexOf("/../", StringComparison.Ordinal) < 0)
        {
            return p;
        }

        List<string> segments = [];
        foreach (string segment in p.Split('/'))
        {
            if (segment == ".." && segments.Count > 0 && segments[segments.Count - 1] is not ("" or ".."))
            {
                segments.RemoveAt(segments.Count - 1);
            }
            else if (segment != ".")
            {
                segments.Add(segment);
            }
        }

        return string.Join("/", segments);
    }
}
