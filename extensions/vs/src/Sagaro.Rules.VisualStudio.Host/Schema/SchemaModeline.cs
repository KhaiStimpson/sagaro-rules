namespace Sagaro.Rules.VisualStudio.Host.Schema;

/// <summary>
/// The <c># yaml-language-server: $schema=...</c> line that gives <c>.sagaro/rules/*.yaml</c> completion and validation
/// in Visual Studio 2026's YAML editor. VS 2026 runs Red Hat's yaml-language-server with fixed settings
/// (schemaStore on, no <c>yaml.schemas</c> an extension can add to), so a modeline in the file is the one mechanism an
/// extension can rely on. It also works in VS Code with the Red Hat YAML extension. See extensions/vs/README.md.
/// </summary>
public static class SchemaModeline
{
    /// <summary>The schema's published <c>$id</c> (schema/sagaro-rule.schema.json).</summary>
    public const string SchemaUrl = "https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-rule.schema.json";

    public const string Line = "# yaml-language-server: $schema=" + SchemaUrl;

    /// <summary>True when the text already has a yaml-language-server modeline (any schema).</summary>
    public static bool HasModeline(string text)
    {
        using StringReader reader = new(text);
        for (string? line = reader.ReadLine(); line is not null; line = reader.ReadLine())
        {
            string trimmed = line.TrimStart();
            if (trimmed.StartsWith("#", StringComparison.Ordinal)
                && trimmed.TrimStart('#').TrimStart().StartsWith("yaml-language-server", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Puts <see cref="Line"/> first, keeping the file's line endings.</summary>
    public static string Add(string text)
    {
        if (HasModeline(text))
        {
            return text;
        }

        string newline = text.Contains("\r\n") ? "\r\n" : "\n";
        return Line + newline + text;
    }

    /// <summary>Rule files under <c>.sagaro/rules</c> folders below <paramref name="root"/> (skipping bin, obj, .git, node_modules).</summary>
    public static IReadOnlyList<string> FindRuleFiles(string root)
    {
        List<string> files = [];
        Collect(root, files, depth: 0);
        return files;
    }

    private static void Collect(string directory, List<string> files, int depth)
    {
        if (depth > 8)
        {
            return;
        }

        string rules = Path.Combine(directory, ".sagaro", "rules");
        if (Directory.Exists(rules))
        {
            files.AddRange(Directory.GetFiles(rules, "*.yaml"));
            files.AddRange(Directory.GetFiles(rules, "*.yml"));
        }

        string[] children;
        try
        {
            children = Directory.GetDirectories(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (string child in children)
        {
            string name = Path.GetFileName(child);
            if (name.StartsWith(".", StringComparison.Ordinal)
                || name.Equals("bin", StringComparison.OrdinalIgnoreCase)
                || name.Equals("obj", StringComparison.OrdinalIgnoreCase)
                || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Collect(child, files, depth + 1);
        }
    }
}
