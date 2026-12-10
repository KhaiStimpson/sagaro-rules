namespace Sagaro.Rules.VisualStudio.Host.Server;

/// <summary>How to start <c>sagaro-rules serve</c>.</summary>
public sealed class ServerLaunchSpec
{
    public ServerLaunchSpec(string fileName, IReadOnlyList<string> arguments, string workingDirectory, ServerSource source)
    {
        FileName = fileName;
        Arguments = arguments;
        WorkingDirectory = workingDirectory;
        Source = source;
    }

    public string FileName { get; }

    public IReadOnlyList<string> Arguments { get; }

    /// <summary>
    /// The solution's folder: MSBuildLocator honours the <c>global.json</c> it finds from here, so the solution's own SDK loads.
    /// </summary>
    public string WorkingDirectory { get; }

    public ServerSource Source { get; }

    /// <summary>Environment variables set for the server process.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["DOTNET_NOLOGO"] = "1",
        ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
    };

    public string CommandLineArguments => CommandLine.Join(Arguments);

    public override string ToString() => $"{CommandLine.Quote(FileName)} {CommandLineArguments}";
}

/// <summary>Where the server came from.</summary>
public enum ServerSource
{
    /// <summary>The <c>Server path</c> option (Tools > Options > Sagaro Rules).</summary>
    Configured,

    /// <summary>The framework-dependent server bundled in the VSIX (<c>server/sagaro-rules.dll</c>).</summary>
    Bundled,

    /// <summary>A <c>sagaro-rules</c> dotnet tool on PATH.</summary>
    Path,
}

/// <summary>The outcome of <see cref="ServerLocator.Resolve"/>: a launch spec, or a plain-words reason there isn't one.</summary>
public sealed class ServerLaunchResult
{
    private ServerLaunchResult(ServerLaunchSpec? spec, string? error)
    {
        Spec = spec;
        Error = error;
    }

    public ServerLaunchSpec? Spec { get; }

    public string? Error { get; }

    public static ServerLaunchResult Found(ServerLaunchSpec spec) => new(spec, null);

    public static ServerLaunchResult NotFound(string error) => new(null, error);
}

/// <summary>Inputs to <see cref="ServerLocator.Resolve"/>, gathered by the package from options and the environment.</summary>
public sealed class ServerLocatorInputs
{
    /// <summary>Tools > Options > Sagaro Rules > Server path: a <c>sagaro-rules.dll</c>, or an executable. Empty: not set.</summary>
    public string? ConfiguredPath { get; set; }

    /// <summary>The VSIX's <c>server</c> folder.</summary>
    public string BundledServerDirectory { get; set; } = "";

    /// <summary>The folder the server runs in (the solution's folder).</summary>
    public string WorkingDirectory { get; set; } = "";

    /// <summary>%PATH%.</summary>
    public string? PathVariable { get; set; }

    /// <summary>%DOTNET_ROOT%.</summary>
    public string? DotnetRoot { get; set; }

    /// <summary>%ProgramFiles%.</summary>
    public string? ProgramFiles { get; set; }

    public static ServerLocatorInputs FromEnvironment(string? configuredPath, string bundledServerDirectory, string workingDirectory) => new()
    {
        ConfiguredPath = configuredPath,
        BundledServerDirectory = bundledServerDirectory,
        WorkingDirectory = workingDirectory,
        PathVariable = System.Environment.GetEnvironmentVariable("PATH"),
        DotnetRoot = System.Environment.GetEnvironmentVariable("DOTNET_ROOT"),
        ProgramFiles = System.Environment.GetEnvironmentVariable("ProgramFiles"),
    };
}

/// <summary>
/// Finds the server, in the spike's order (docs/spikes/cli-serve.md): the configured path, then the bundled
/// <c>server/sagaro-rules.dll</c> (run with <c>dotnet</c>), then a <c>sagaro-rules</c> tool on PATH.
/// </summary>
public static class ServerLocator
{
    public const string ServerAssemblyName = "sagaro-rules.dll";

    public const string ToolExecutableName = "sagaro-rules.exe";

    public const string ServeCommand = "serve";

    public static ServerLaunchResult Resolve(ServerLocatorInputs inputs, Func<string, bool> fileExists)
    {
        string? configured = inputs.ConfiguredPath?.Trim().Trim('"');
        if (!string.IsNullOrEmpty(configured))
        {
            if (!fileExists(configured!))
            {
                return ServerLaunchResult.NotFound(
                    $"The server path in Tools > Options > Sagaro Rules doesn't exist: {configured}");
            }

            return configured!.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? WithDotnet(configured, ServerSource.Configured, inputs, fileExists)
                : ServerLaunchResult.Found(new ServerLaunchSpec(configured, [ServeCommand], inputs.WorkingDirectory, ServerSource.Configured));
        }

        if (!string.IsNullOrEmpty(inputs.BundledServerDirectory))
        {
            string bundled = Path.Combine(inputs.BundledServerDirectory, ServerAssemblyName);
            if (fileExists(bundled))
            {
                return WithDotnet(bundled, ServerSource.Bundled, inputs, fileExists);
            }
        }

        string? tool = FindOnPath(ToolExecutableName, inputs.PathVariable, fileExists);
        if (tool is not null)
        {
            return ServerLaunchResult.Found(new ServerLaunchSpec(tool, [ServeCommand], inputs.WorkingDirectory, ServerSource.Path));
        }

        return ServerLaunchResult.NotFound(
            "The Sagaro Rules server wasn't found: it isn't bundled with this extension and sagaro-rules isn't on PATH. "
            + "Reinstall the extension, or set Tools > Options > Sagaro Rules > Server path.");
    }

    /// <summary>Finds <c>dotnet.exe</c>: %DOTNET_ROOT%, then PATH, then %ProgramFiles%\dotnet.</summary>
    public static string? FindDotnet(ServerLocatorInputs inputs, Func<string, bool> fileExists)
    {
        if (!string.IsNullOrEmpty(inputs.DotnetRoot))
        {
            string candidate = Path.Combine(inputs.DotnetRoot, "dotnet.exe");
            if (fileExists(candidate))
            {
                return candidate;
            }
        }

        string? onPath = FindOnPath("dotnet.exe", inputs.PathVariable, fileExists);
        if (onPath is not null)
        {
            return onPath;
        }

        if (!string.IsNullOrEmpty(inputs.ProgramFiles))
        {
            string candidate = Path.Combine(inputs.ProgramFiles, "dotnet", "dotnet.exe");
            if (fileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static string? FindOnPath(string fileName, string? pathVariable, Func<string, bool> fileExists)
    {
        if (string.IsNullOrEmpty(pathVariable))
        {
            return null;
        }

        foreach (string entry in pathVariable!.Split([';'], StringSplitOptions.RemoveEmptyEntries))
        {
            string directory = entry.Trim().Trim('"');
            if (directory.Length == 0 || directory.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                continue;
            }

            string candidate = Path.Combine(directory, fileName);
            if (fileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static ServerLaunchResult WithDotnet(string assembly, ServerSource source, ServerLocatorInputs inputs, Func<string, bool> fileExists)
    {
        string? dotnet = FindDotnet(inputs, fileExists);
        return dotnet is null
            ? ServerLaunchResult.NotFound(
                "The Sagaro Rules server needs the .NET 10 runtime, and dotnet.exe wasn't found. Install .NET 10 from https://dot.net.")
            : ServerLaunchResult.Found(new ServerLaunchSpec(dotnet, [assembly, ServeCommand], inputs.WorkingDirectory, source));
    }
}
