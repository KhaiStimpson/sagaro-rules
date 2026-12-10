using System.CommandLine;
using Sagaro.Rules.Cli.Serve;

namespace Sagaro.Rules.Cli.Commands;

/// <summary><c>sagaro-rules serve</c>: the IDE extensions' JSON-RPC server on stdin/stdout (docs/protocol.md).</summary>
internal static class ServeCommand
{
    public static Command Create(CliEnvironment env)
    {
        Command command = new("serve", "Run the JSON-RPC server the IDE extensions talk to (stdin/stdout, LSP framing; logs on stderr).");
        command.SetAction(async (_, cancellationToken) =>
        {
            if (env.ProtocolInput is null || env.ProtocolOutput is null)
            {
                await env.Error.WriteLineAsync("serve needs stdin and stdout.").ConfigureAwait(false);
                return ExitCodes.UsageError;
            }

            return await SagaroServer.RunAsync(env.ProtocolInput, env.ProtocolOutput, env.Error, env.Store, cancellationToken).ConfigureAwait(false);
        });
        return command;
    }
}
