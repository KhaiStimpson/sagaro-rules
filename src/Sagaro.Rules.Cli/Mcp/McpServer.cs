using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sagaro.Rules.Cli.Mcp;

/// <summary>
/// <c>sagaro-rules mcp</c>: a Model Context Protocol server over stdio (newline-delimited JSON-RPC 2.0) for Claude Code.
/// It is a thin layer over serve's handlers (<see cref="McpTools"/>): the workspace loads once in the background and stays
/// warm, so tools answer in milliseconds after the first. Logs go to stderr; stdout carries only protocol messages.
/// </summary>
internal sealed class McpServer : IDisposable
{
    /// <summary>MCP revisions this server speaks; it answers with the client's when it knows it, else the newest.</summary>
    private static readonly string[] ProtocolVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    private static readonly JsonSerializerOptions WireOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly McpTools _tools;
    private readonly TextWriter _log;
    private readonly SemaphoreSlim _write = new(1, 1);

    public McpServer(McpTools tools, TextWriter log)
    {
        _tools = tools;
        _log = log;
    }

    public void Dispose() => _write.Dispose();

    public static string Version =>
        typeof(McpServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    /// <summary>Reads requests until the input ends; each request is handled on its own task so a slow tool doesn't block ping.</summary>
    public async Task RunAsync(Stream input, Stream output, CancellationToken cancellationToken)
    {
        using StreamReader reader = new(input, new UTF8Encoding(false));
        StreamWriter writer = new(output, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        List<Task> running = [];
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (line.Trim().Length == 0)
            {
                continue;
            }

            running.Add(Task.Run(() => HandleLineAsync(line, writer, cancellationToken), cancellationToken));
            running.RemoveAll(t => t.IsCompleted);
        }

        await Task.WhenAll(running).ConfigureAwait(false);
    }

    /// <summary>One message in, at most one response out (notifications get none).</summary>
    internal async Task<JsonObject?> HandleAsync(JsonObject message, CancellationToken cancellationToken)
    {
        JsonNode? id = message["id"]?.DeepClone();
        if (message["method"] is { } given && given.GetValueKind() != JsonValueKind.String)
        {
            return Error(id, -32600, "Invalid request");
        }

        string method = message["method"]?.GetValue<string>() ?? "";
        JsonObject parameters = message["params"] as JsonObject ?? [];
        if (id is null)
        {
            return null; // notifications/initialized, notifications/cancelled, ...
        }

        try
        {
            JsonNode result = method switch
            {
                "initialize" => Initialize(parameters),
                "ping" => new JsonObject(),
                "tools/list" => new JsonObject { ["tools"] = _tools.List() },
                "tools/call" => await _tools.CallAsync(parameters["name"]?.GetValue<string>() ?? "", parameters["arguments"] as JsonObject ?? [], cancellationToken).ConfigureAwait(false),
                "resources/list" => new JsonObject { ["resources"] = new JsonArray() },
                "prompts/list" => new JsonObject { ["prompts"] = new JsonArray() },
                _ => throw new McpException(-32601, $"Method not found: {method}"),
            };
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        }
        catch (McpException e)
        {
            return Error(id, e.Code, e.Message);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await _log.WriteLineAsync($"mcp: {method} failed: {e}").ConfigureAwait(false);
            return Error(id, -32603, e.Message);
        }
    }

    private static JsonObject Initialize(JsonObject parameters)
    {
        string requested = parameters["protocolVersion"]?.GetValue<string>() ?? ProtocolVersions[0];
        return new JsonObject
        {
            ["protocolVersion"] = ProtocolVersions.Contains(requested) ? requested : ProtocolVersions[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = "sagaro-rules", ["version"] = Version },
            ["instructions"] = "Sagaro Rules: this repo's coding rules (and the user's own, from ~/.sagaro) as Roslyn analyzers. "
                + "Use check before opening a PR, list_rules/explain_rule to see what applies, and preview_matches + run_examples before create_rule. "
                + "New rules go to the user's store unless they ask for the repo; promote moves one into the repo. "
                + "Create rules only when the user asks (or runs /sagaro-from-reviews or /sagaro-rule): never offer to turn a correction into a rule unprompted.",
        };
    }

    private async Task HandleLineAsync(string line, StreamWriter writer, CancellationToken cancellationToken)
    {
        JsonObject? response;
        try
        {
            response = JsonNode.Parse(line) is JsonObject message
                ? await HandleAsync(message, cancellationToken).ConfigureAwait(false)
                : Error(null, -32600, "Invalid request");
        }
        catch (JsonException)
        {
            response = Error(null, -32700, "Parse error");
        }

        if (response is null)
        {
            return;
        }

        await _write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await writer.WriteLineAsync(response.ToJsonString(WireOptions)).ConfigureAwait(false);
        }
        finally
        {
            _write.Release();
        }
    }

    private static JsonObject Error(JsonNode? id, int code, string message) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}

/// <summary>A JSON-RPC error the client should see as-is.</summary>
internal sealed class McpException(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}
