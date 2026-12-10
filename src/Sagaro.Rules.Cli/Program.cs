using Sagaro.Rules.Cli;

// serve speaks JSON-RPC on stdout: take the real stdout first, then send every stray Console.Write to stderr.
Stream? protocolOutput = null;
if (args.Length > 0 && args[0] is "serve" or "mcp")
{
    protocolOutput = Console.OpenStandardOutput();
    Console.SetOut(Console.Error);
}

// Claude Code reads hook output as UTF-8.
if (args.Length > 0 && args[0] == "hook")
{
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
}

// MSBuildLocator must run before any MSBuild type is JIT-compiled, so nothing else happens in this method. Hooks skip it:
// most hook calls never load a solution, and the one that does registers first (WorkspaceLoader.LoadPathAsync).
if (args.Length == 0 || args[0] != "hook")
{
    MSBuildSetup.EnsureRegistered();
}

return await CliApp.RunAsync(args, CliEnvironment.FromConsole(protocolOutput), CancellationToken.None).ConfigureAwait(false);
