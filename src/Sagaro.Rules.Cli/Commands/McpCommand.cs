using System.CommandLine;
using Sagaro.Rules.Cli.Mcp;
using Sagaro.Rules.Cli.Store;

namespace Sagaro.Rules.Cli.Commands;

/// <summary><c>sagaro-rules mcp</c>: the MCP server Claude Code's plugin runs (stdio; docs/claude-code.md).</summary>
internal static class McpCommand
{
    public static Command Create(CliEnvironment env)
    {
        Option<string?> workspace = new("--workspace") { Description = "The repo folder or solution (default: the current folder). An unexpanded ${...} is ignored." };
        Command command = new("mcp", "Run the Model Context Protocol server for Claude Code (stdin/stdout; logs on stderr).");
        command.Options.Add(workspace);
        command.SetAction(async (parse, cancellationToken) =>
        {
            if (env.ProtocolInput is null || env.ProtocolOutput is null)
            {
                await env.Error.WriteLineAsync("mcp needs stdin and stdout.").ConfigureAwait(false);
                return ExitCodes.UsageError;
            }

            string directory = Directory(parse.GetValue(workspace), env.CurrentDirectory);
            await env.Error.WriteLineAsync($"sagaro-rules mcp {McpServer.Version}: {directory}").ConfigureAwait(false);
            using McpTools tools = new(env, directory);
            using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            string root = RepoIdentity.Resolve(directory).Root;
            Task pipe = HookPipe.ServeAsync(HookPipe.NameFor(root), tools, env.Error, lifetime.Token);
            using McpServer server = new(tools, env.Error);
            await server.RunAsync(env.ProtocolInput, env.ProtocolOutput, cancellationToken).ConfigureAwait(false);
            await lifetime.CancelAsync().ConfigureAwait(false);
            await pipe.ConfigureAwait(false);
            return ExitCodes.Ok;
        });
        return command;
    }

    /// <summary><paramref name="given"/> when it is a real path (Claude Code may pass ${CLAUDE_PROJECT_DIR} unexpanded), else <paramref name="current"/>.</summary>
    public static string Directory(string? given, string current)
    {
        if (string.IsNullOrWhiteSpace(given) || given.Contains("${", StringComparison.Ordinal))
        {
            return current;
        }

        string full = Path.GetFullPath(given, current);
        return File.Exists(full) ? Path.GetDirectoryName(full)! : System.IO.Directory.Exists(full) ? full : current;
    }
}
