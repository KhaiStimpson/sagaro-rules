using System.Text.Json.Nodes;

namespace Sagaro.Rules.Cli.Hooks;

/// <summary>The JSON a hook prints for Claude Code.</summary>
internal static class HookAnswer
{
    /// <summary><c>{ "hookSpecificOutput": { "hookEventName": ..., &lt;fields&gt; } }</c>.</summary>
    public static JsonObject Specific(string eventName, JsonObject fields)
    {
        JsonObject specific = new() { ["hookEventName"] = eventName };
        foreach ((string key, JsonNode? value) in fields.ToList())
        {
            fields.Remove(key);
            specific[key] = value;
        }

        return new JsonObject { ["hookSpecificOutput"] = specific };
    }
}
