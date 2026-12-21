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
        root.Options.Add(new Option<bool>(NoStoreOption) { Description = "Ignore the user rule store (~/.sagaro) for this run (docs/store.md).", Recursive = true });
        root.Subcommands.Add(TestCommand.Create(env));
        root.Subcommands.Add(DiscoverCommand.Create(env));
        root.Subcommands.Add(FixAllCommand.Create(env));
        root.Subcommands.Add(BaselineCommand.Create(env));
        root.Subcommands.Add(PrScanCommand.Create(env));
        root.Subcommands.Add(CheckCommand.Create(env));
        root.Subcommands.Add(ListCommand.Create(env));
        root.Subcommands.Add(PromoteCommand.Create(env));
        root.Subcommands.Add(AdoptCommand.Create(env));
        root.Subcommands.Add(ExportCommand.Create(env));
        root.Subcommands.Add(ConfigCommand.Create(env));
        root.Subcommands.Add(InstallLocalCommand.CreateInstall(env));
        root.Subcommands.Add(InstallLocalCommand.CreateUninstall(env));
        root.Subcommands.Add(ServeCommand.Create(env));
        root.Subcommands.Add(McpCommand.Create(env));
        root.Subcommands.Add(HookCommand.Create(env));
        root.Subcommands.Add(BenchCommand.Create(env));
        return root;
    }

    /// <summary>Every command reads the store unless this is given (or <c>SAGARO_NO_STORE=1</c>, or <c>store.enabled: false</c>).</summary>
    public const string NoStoreOption = "--no-store";

    public static async Task<int> RunAsync(string[] args, CliEnvironment env, CancellationToken cancellationToken)
    {
        if (args.Contains(NoStoreOption, StringComparer.Ordinal))
        {
            env = env.WithoutStore();
        }

        ParseResult parsed = CreateRoot(env).Parse(args);
        if (parsed.Errors.Count > 0)
        {
            foreach (ParseError error in parsed.Errors)
            {
                await env.Error.WriteLineAsync(error.Message);
            }

            await env.Error.WriteLineAsync("Run sagaro-rules --help for usage.");
            return ExitCodes.UsageError;
        }

        // System.CommandLine prints no help at all for a hidden command, even when asked for that command's own.
        parsed.CommandResult.Command.Hidden = false;
        return await parsed.InvokeAsync(new InvocationConfiguration { Output = env.Output, Error = env.Error }, cancellationToken);
    }
}
