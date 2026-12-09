using System.CommandLine;
using System.CommandLine.Parsing;
using Sagaro.Rules.Cli.Commands;

namespace Sagaro.Rules.Cli;

/// <summary>The <c>sagaro-rules</c> command line. Usage errors exit with <see cref="ExitCodes.UsageError"/>.</summary>
internal static class CliApp
{
    public static RootCommand CreateRoot(CliEnvironment env)
    {
        RootCommand root = new("Sagaro Rules: your team's coding rules as Roslyn analyzers. Docs: docs/cli.md");
        root.Subcommands.Add(TestCommand.Create(env));
        root.Subcommands.Add(DiscoverCommand.Create(env));
        root.Subcommands.Add(FixAllCommand.Create(env));
        root.Subcommands.Add(BaselineCommand.Create(env));
        root.Subcommands.Add(PrScanCommand.Create(env));
        root.Subcommands.Add(ServeCommand.Create(env));
        root.Subcommands.Add(BenchCommand.Create(env));
        return root;
    }

    public static async Task<int> RunAsync(string[] args, CliEnvironment env, CancellationToken cancellationToken)
    {
        ParseResult parsed = CreateRoot(env).Parse(args);
        if (parsed.Errors.Count > 0)
        {
            foreach (ParseError error in parsed.Errors)
            {
                await env.Error.WriteLineAsync(error.Message).ConfigureAwait(false);
            }

            await env.Error.WriteLineAsync("Run sagaro-rules --help for usage.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        return await parsed.InvokeAsync(new InvocationConfiguration { Output = env.Output, Error = env.Error }, cancellationToken).ConfigureAwait(false);
    }
}
