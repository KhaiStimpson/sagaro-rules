using System.Text.Json.Nodes;

namespace Sagaro.Rules.PrBot.Testing;

/// <summary>Builder over a payload file: change only what a test is about, e.g. <c>.With("comment.body", "...")</c>.</summary>
public sealed class JsonPayload
{
    private readonly JsonNode _root;

    private JsonPayload(JsonNode root) => _root = root;

    public static JsonPayload From(string fileName) => new(JsonNode.Parse(PayloadFiles.Read(fileName))!);

    /// <summary>Sets a dotted path (<c>comment.user.login</c>) to a string, number, bool or null.</summary>
    public JsonPayload With(string path, object? value)
    {
        string[] parts = path.Split('.');
        JsonObject target = _root.AsObject();
        foreach (string part in parts[..^1])
        {
            target = target[part]!.AsObject();
        }

        target[parts[^1]] = value switch
        {
            null => null,
            string s => JsonValue.Create(s),
            int i => JsonValue.Create(i),
            long l => JsonValue.Create(l),
            bool b => JsonValue.Create(b),
            _ => throw new ArgumentException($"Unsupported value type {value.GetType().Name}.", nameof(value)),
        };
        return this;
    }

    public override string ToString() => _root.ToJsonString();
}
