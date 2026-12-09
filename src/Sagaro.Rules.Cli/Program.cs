using Sagaro.Rules.Cli;

// serve speaks JSON-RPC on stdout: take the real stdout first, then send every stray Console.Write to stderr.
Stream? protocolOutput = null;
if (args.Length > 0 && args[0] == "serve")
{
    protocolOutput = Console.OpenStandardOutput();
    Console.SetOut(Console.Error);
}

// MSBuildLocator must run before any MSBuild type is JIT-compiled, so nothing else happens in this method.
MSBuildSetup.EnsureRegistered();
return await CliApp.RunAsync(args, CliEnvironment.FromConsole(protocolOutput), CancellationToken.None).ConfigureAwait(false);
