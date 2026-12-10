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
}
