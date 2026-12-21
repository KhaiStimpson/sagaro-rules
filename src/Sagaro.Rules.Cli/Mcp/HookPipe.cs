using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sagaro.Rules.Cli.Commands;

namespace Sagaro.Rules.Cli.Mcp;

/// <summary>
/// How Claude Code's hooks reach the warm workspace: the MCP server listens on a named pipe per repo
/// (<c>sagaro-rules-&lt;hash of the repo root&gt;</c>, current user only) and answers one-line JSON check requests, so a
/// post-edit or pre-PR check takes milliseconds instead of a solution load. No server: the hook falls back or skips.
/// </summary>
internal static class HookPipe
{
    public static string NameFor(string repoRoot)
    {
        string normalized = Path.GetFullPath(repoRoot).Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized + "|" + Environment.UserName));
        return "sagaro-rules-" + Convert.ToHexStringLower(hash)[..16];
    }

    /// <summary>Serves check requests until <paramref name="cancellationToken"/> fires.</summary>
    public static async Task ServeAsync(string name, McpTools tools, TextWriter log, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose(); // left open, it would take the next server's requests and never answer them
                return;
            }
            catch (IOException e)
            {
                pipe?.Dispose();
                await log.WriteLineAsync($"mcp: hook pipe {name} unavailable: {e.Message}").ConfigureAwait(false);
                return;
            }

            // Not cancelled with the token: AnswerAsync has to run, to close the pipe.
            _ = Task.Run(() => AnswerAsync(pipe, tools, log, cancellationToken), CancellationToken.None);
        }
    }

    /// <summary>Asks the warm server for a check; null when no server is listening (or it doesn't answer in time).</summary>
    public static async Task<JsonObject?> CheckAsync(string repoRoot, JsonObject request, TimeSpan timeout, CancellationToken cancellationToken) =>
        (await AskAsync(repoRoot, request, timeout, cancellationToken).ConfigureAwait(false)).Answer;

    /// <summary>
    /// Asks the warm server for a check, and says what happened: no server to connect to, an answer, no answer within
    /// <paramref name="timeout"/> (or before <paramref name="cancellationToken"/> fired), or a connection that broke.
    /// </summary>
    public static async Task<PipeReply> AskAsync(string repoRoot, JsonObject request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using NamedPipeClientStream pipe = new(".", NameFor(repoRoot), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            using CancellationTokenSource connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connect.CancelAfter(TimeSpan.FromMilliseconds(500));
            await pipe.ConnectAsync(connect.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or TimeoutException or UnauthorizedAccessException)
        {
            return new PipeReply(PipeStatus.NoServer, null);
        }

        try
        {
            using CancellationTokenSource answer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            answer.CancelAfter(timeout);
            StreamWriter writer = new(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            await writer.WriteLineAsync(request.ToJsonString().AsMemory(), answer.Token).ConfigureAwait(false);
            using StreamReader reader = new(pipe, new UTF8Encoding(false));

            // WaitAsync: give up at the deadline even if a pipe read doesn't notice the cancellation.
            string? line = await reader.ReadLineAsync(answer.Token).AsTask().WaitAsync(answer.Token).ConfigureAwait(false);
            return line is not null && JsonNode.Parse(line) is JsonObject json ? new PipeReply(PipeStatus.Answered, json) : new PipeReply(PipeStatus.Dropped, null);
        }
        catch (OperationCanceledException)
        {
            return new PipeReply(PipeStatus.TimedOut, null);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new PipeReply(PipeStatus.Dropped, null);
        }
    }

    private static async Task AnswerAsync(NamedPipeServerStream pipe, McpTools tools, TextWriter log, CancellationToken cancellationToken)
    {
        await using (pipe.ConfigureAwait(false))
        {
            try
            {
                using StreamReader reader = new(pipe, new UTF8Encoding(false), leaveOpen: true);
                StreamWriter writer = new(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
                string? line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                await log.WriteLineAsync($"mcp: hook pipe request {line}").ConfigureAwait(false);
                JsonObject response;
                try
                {
                    JsonObject request = JsonNode.Parse(line ?? "{}") as JsonObject ?? [];
                    if (request["ifReady"]?.GetValue<bool>() == true && !tools.Server.IsLoaded)
                    {
                        // A post-edit check shouldn't hold up an edit while the solution is still loading.
                        throw new InvalidOperationException("The workspace is still loading.");
                    }

                    string[]? files = request["files"] is JsonArray f ? [.. f.Select(x => x!.GetValue<string>())] : null;
                    CheckReport report = await tools.RunCheckAsync(files, request["changedSince"]?.GetValue<string>(), wholeFiles: false, cancellationToken).ConfigureAwait(false);
                    response = new JsonObject { ["ok"] = true, ["report"] = JsonSerializer.SerializeToNode(HookReport.From(report), CliJson.Options) };
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    response = new JsonObject { ["ok"] = false, ["error"] = e.Message };
                }

                await writer.WriteLineAsync(response.ToJsonString().AsMemory(), cancellationToken).ConfigureAwait(false);
                await writer.DisposeAsync().ConfigureAwait(false);
                await log.WriteLineAsync($"mcp: hook pipe answered in {watch.ElapsedMilliseconds} ms").ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException)
            {
                await log.WriteLineAsync($"mcp: hook pipe request dropped: {e.Message}").ConfigureAwait(false);
            }
        }
    }
}

/// <summary>What became of a check request over the pipe.</summary>
internal enum PipeStatus
{
    /// <summary>No server listens for this repo.</summary>
    NoServer,

    /// <summary>The server answered (<see cref="PipeReply.Answer"/>; its <c>ok</c> says whether the check ran).</summary>
    Answered,

    /// <summary>The server took the request but didn't answer in time.</summary>
    TimedOut,

    /// <summary>The connection broke, or the answer wasn't JSON.</summary>
    Dropped,
}

/// <summary>A pipe request's outcome, and the server's answer when there is one.</summary>
internal sealed record PipeReply(PipeStatus Status, JsonObject? Answer);

/// <summary>A check's findings as the hooks read them (from the pipe, or from <c>check --format json</c>).</summary>
internal sealed record HookReport(IReadOnlyList<HookFinding> Findings, int Baselined, IReadOnlyList<string> Warnings)
{
    public static HookReport From(CheckReport report) => new(
        [.. report.Findings.Select(f => new HookFinding(f.Path, f.Line, f.Column, f.Severity, f.RuleId, f.Message, Sagaro.Rules.Core.Authoring.RuleLayers.ToName(f.Layer)))],
        report.Baselined,
        report.Warnings);
}

internal sealed record HookFinding(string Path, int Line, int Column, string Severity, string RuleId, string Message, string Layer);
