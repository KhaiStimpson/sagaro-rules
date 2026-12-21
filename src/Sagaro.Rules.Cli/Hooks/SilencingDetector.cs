using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Sagaro.Rules.Cli.Hooks;

/// <summary>
/// The silencing hook (<c>claude.silencing</c>): finds edits that switch an SR rule off instead of fixing the code, and has
/// Claude Code ask the user about them.
/// </summary>
internal static partial class SilencingDetector
{
    /// <summary>
    /// An edit that silences an SR rule: more <c>#pragma warning disable SR...</c> or <c>[SuppressMessage]</c> for an SR id,
    /// SR ids added to <c>NoWarn</c>, <c>dotnet_diagnostic.SR....severity = none/silent</c>, or a baseline that grows.
    /// </summary>
    public static JsonObject? Check(string directory, JsonObject hook)
    {
        string tool = hook["tool_name"]?.GetValue<string>() ?? "";
        JsonObject? input = hook["tool_input"] as JsonObject;
        string? file = input?["file_path"]?.GetValue<string>();
        if (input is null || file is null || tool is not ("Edit" or "Write" or "MultiEdit"))
        {
            return null;
        }

        string path = Path.GetFullPath(file, directory);
        string before = File.Exists(path) ? File.ReadAllText(path) : "";
        string after = tool switch
        {
            "Write" => input["content"]?.GetValue<string>() ?? "",
            "Edit" => Apply(before, input),
            _ => (input["edits"] as JsonArray ?? []).OfType<JsonObject>().Aggregate(before, Apply),
        };

        List<string> found = [.. Silencers(path, before, after)];
        if (found.Count == 0)
        {
            return null;
        }

        string what = string.Join("; ", found);
        return HookAnswer.Specific("PreToolUse", new JsonObject
        {
            ["permissionDecision"] = "ask",
            ["permissionDecisionReason"] = $"Sagaro Rules: this edit silences a team rule ({what}) in {Path.GetFileName(path)}. Allow it only if the rule really doesn't apply here; otherwise fix the code. (claude.silencing: ask)",
        });
    }

    /// <summary>Each way <paramref name="after"/> silences an SR rule more than <paramref name="before"/> did.</summary>
    public static IEnumerable<string> Silencers(string path, string before, string after)
    {
        string name = Path.GetFileName(path).ToLowerInvariant();
        string normalized = path.Replace('\\', '/');
        IEnumerable<(string Label, Regex Pattern)> checks = name switch
        {
            _ when name.EndsWith(".cs", StringComparison.Ordinal) => [("#pragma warning disable", PragmaDisable()), ("[SuppressMessage]", SuppressMessage())],
            _ when name.EndsWith(".csproj", StringComparison.Ordinal) || name.EndsWith(".props", StringComparison.Ordinal) || name.EndsWith(".targets", StringComparison.Ordinal) => [("NoWarn", NoWarn())],
            _ when name == ".editorconfig" || name.EndsWith(".globalconfig", StringComparison.Ordinal) => [("severity none", EditorConfigOff())],
            _ => [],
        };
        foreach ((string label, Regex pattern) in checks)
        {
            Dictionary<string, int> was = Ids(pattern, before);
            foreach ((string id, int count) in Ids(pattern, after))
            {
                if (count > was.GetValueOrDefault(id))
                {
                    yield return $"{label} {id}";
                }
            }
        }

        bool baseline = name.EndsWith(".json", StringComparison.Ordinal)
            && (normalized.Contains("/.sagaro/baseline/", StringComparison.OrdinalIgnoreCase) || normalized.Contains("/baseline/", StringComparison.OrdinalIgnoreCase) && normalized.Contains("/repos/", StringComparison.OrdinalIgnoreCase));
        if (baseline && Fingerprint().Count(after) > Fingerprint().Count(before))
        {
            yield return $"baseline {Path.GetFileNameWithoutExtension(path).ToUpperInvariant()} grows from {Fingerprint().Count(before)} to {Fingerprint().Count(after)} entries";
        }
    }

    private static Dictionary<string, int> Ids(Regex pattern, string text)
    {
        Dictionary<string, int> ids = new(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in pattern.Matches(text))
        {
            foreach (Match id in SrId().Matches(match.Value))
            {
                ids[id.Value.ToUpperInvariant()] = ids.GetValueOrDefault(id.Value.ToUpperInvariant()) + 1;
            }
        }

        return ids;
    }

    private static string Apply(string text, JsonObject edit)
    {
        string old = edit["old_string"]?.GetValue<string>() ?? "";
        string replacement = edit["new_string"]?.GetValue<string>() ?? "";
        if (old.Length == 0)
        {
            return text + replacement;
        }

        if (edit["replace_all"]?.GetValue<bool>() == true)
        {
            return text.Replace(old, replacement, StringComparison.Ordinal);
        }

        int at = text.IndexOf(old, StringComparison.Ordinal);
        return at < 0 ? text + replacement : text[..at] + replacement + text[(at + old.Length)..];
    }

    [GeneratedRegex(@"#\s*pragma\s+warning\s+disable\b[^\r\n]*", RegexOptions.IgnoreCase)]
    private static partial Regex PragmaDisable();

    [GeneratedRegex(@"SuppressMessage\s*\([^)]*\)", RegexOptions.IgnoreCase)]
    private static partial Regex SuppressMessage();

    [GeneratedRegex(@"<NoWarn>[^<]*</NoWarn>", RegexOptions.IgnoreCase)]
    private static partial Regex NoWarn();

    [GeneratedRegex(@"dotnet_diagnostic\.SR\d{4}\.severity\s*=\s*(none|silent)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EditorConfigOff();

    [GeneratedRegex(@"\bSR\d{4}\b", RegexOptions.IgnoreCase)]
    private static partial Regex SrId();

    [GeneratedRegex(@"""fingerprint""\s*:")]
    private static partial Regex Fingerprint();
}
