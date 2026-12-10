using System.CommandLine;
using Sagaro.Rules.Cli.Workspace;

namespace Sagaro.Rules.Cli.Commands;

/// <summary><c>sagaro-rules export --format claude-md</c>: the active rules (every layer) as a Markdown summary, e.g. for CLAUDE.md.</summary>
internal static class ExportCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string?> path = new("path") { Description = "A folder in the repo (default: the current folder).", Arity = ArgumentArity.ZeroOrOne };
        Option<string> format = CommandSupport.FormatOption("claude-md");
        Option<string?> output = new("--output") { Description = "Write into this file (e.g. CLAUDE.md) between the sagaro-rules markers, replacing a previous export; the rest of the file is kept." };
        Command command = new("export", "Export the active rules (repo and user store) as a compact summary, e.g. for CLAUDE.md.");
        command.Arguments.Add(path);
        command.Options.Add(format);
        command.Options.Add(output);
        command.SetAction((parse, _) => Task.FromResult(Run(env, parse.GetValue(path), parse.GetValue(output))));
        return command;
    }

    private static int Run(CliEnvironment env, string? path, string? output)
    {
        RuleInventory inventory = RuleInventory.Scan(Path.GetFullPath(path ?? env.CurrentDirectory, env.CurrentDirectory), env.Store);
        string summary = RulesSummary.Render(inventory, int.MaxValue);
        if (output is null)
        {
            env.Output.Write(summary);
            return ExitCodes.Ok;
        }

        string file = Path.GetFullPath(output, env.CurrentDirectory);
        string? existing = File.Exists(file) ? File.ReadAllText(file) : null;
        File.WriteAllText(file, RulesSummary.Splice(existing, summary));
        env.Output.WriteLine($"Wrote {inventory.Active.Count()} rules to {file}{(existing is null ? "" : " (between the sagaro-rules markers)")}.");
        return ExitCodes.Ok;
    }
}
