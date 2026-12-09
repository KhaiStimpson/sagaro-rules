using System.Text;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Baselines;

/// <summary>
/// Reads and writes <c>&lt;root&gt;/.sagaro/baseline/&lt;id&gt;.json</c>:
/// <c>{ "ruleId": "SR0001", "entries": [ { "file": "src/A.cs", "fingerprint": "…", "snippet": "…" } ] }</c>.
/// The root is the folder that holds <c>.sagaro</c>, so a baseline file's own path says what its paths are relative to.
/// </summary>
public static class BaselineFile
{
    /// <summary>The folder baselines live in, relative to the repo root.</summary>
    public const string RelativeFolder = ".sagaro/baseline";

    public static bool IsBaselineFile(string path)
    {
        string p = path.Replace('\\', '/');
        int slash = p.LastIndexOf('/');
        return slash >= 0
            && p.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            && p.Substring(0, slash).EndsWith("/" + RelativeFolder, StringComparison.OrdinalIgnoreCase);
    }

    public static string PathFor(string repoRoot, string ruleId) =>
        Path.Combine(repoRoot, ".sagaro", "baseline", RuleIds.Normalize(ruleId) + ".json");

    /// <summary>The repo root a baseline file belongs to: <c>C:/repo/.sagaro/baseline/SR0001.json</c> → <c>C:/repo</c> (forward slashes).</summary>
    public static string RootOf(string baselinePath)
    {
        string p = RulePaths.Normalize(baselinePath);
        int i = p.LastIndexOf("/" + RelativeFolder + "/", StringComparison.OrdinalIgnoreCase);
        return i >= 0 ? p.Substring(0, i) : "";
    }

    /// <summary>
    /// Parses a baseline. <paramref name="fallbackRuleId"/> (usually the file name) is used when the file has no
    /// <c>ruleId</c>; an empty object or <c>{ "entries": [] }</c> is an empty baseline.
    /// </summary>
    public static BaselineParseResult Parse(string text, string fallbackRuleId)
    {
        if (!MiniJson.TryParse(text, out object? root, out string? error))
        {
            return BaselineParseResult.Failure("The baseline isn't valid JSON: " + error + ".");
        }

        if (root is not Dictionary<string, object?> obj)
        {
            return BaselineParseResult.Failure("The baseline should be a JSON object with an \"entries\" list.");
        }

        string ruleId = obj.TryGetValue("ruleId", out object? id) && id is string s && s.Length > 0 ? RuleIds.Normalize(s) : RuleIds.Normalize(fallbackRuleId);
        List<BaselineEntry> entries = [];
        if (obj.TryGetValue("entries", out object? rawEntries) && rawEntries is not null)
        {
            if (rawEntries is not List<object?> list)
            {
                return BaselineParseResult.Failure("\"entries\" should be a list.");
            }

            foreach (object? item in list)
            {
                if (item is not Dictionary<string, object?> entry
                    || !TryString(entry, "file", out string file)
                    || !TryString(entry, "fingerprint", out string fingerprint))
                {
                    return BaselineParseResult.Failure("Each entry needs a \"file\" and a \"fingerprint\".");
                }

                TryString(entry, "snippet", out string snippet);
                entries.Add(new BaselineEntry(RulePaths.Normalize(file), fingerprint, snippet));
            }
        }

        return BaselineParseResult.Success(new Baseline(ruleId, entries));
    }

    public static string Render(Baseline baseline)
    {
        StringBuilder sb = new();
        sb.Append("{\n  \"ruleId\": ").Append(MiniJson.Quote(baseline.RuleId)).Append(",\n  \"entries\": [");
        for (int i = 0; i < baseline.Entries.Count; i++)
        {
            BaselineEntry entry = baseline.Entries[i];
            sb.Append(i == 0 ? "\n" : ",\n")
                .Append("    { \"file\": ").Append(MiniJson.Quote(entry.File))
                .Append(", \"fingerprint\": ").Append(MiniJson.Quote(entry.Fingerprint))
                .Append(", \"snippet\": ").Append(MiniJson.Quote(entry.Snippet))
                .Append(" }");
        }

        sb.Append(baseline.Entries.Count == 0 ? "]\n}\n" : "\n  ]\n}\n");
        return sb.ToString();
    }

    private static bool TryString(Dictionary<string, object?> obj, string key, out string value)
    {
        value = obj.TryGetValue(key, out object? raw) && raw is string s ? s : "";
        return value.Length > 0;
    }
}
