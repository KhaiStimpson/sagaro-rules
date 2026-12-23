using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Store;

namespace Sagaro.Rules.Cli;

/// <summary>
/// Where a command reads and writes: the console in the real tool, string writers and a temp folder in tests.
/// Colour is only used on a real terminal without <c>NO_COLOR</c>, and never carries meaning on its own.
/// </summary>
internal sealed class CliEnvironment(TextWriter output, TextWriter error, string currentDirectory, bool useColor = false, Stream? protocolInput = null, Stream? protocolOutput = null, string? storeHome = null)
{
    public TextWriter Output { get; } = output;

    public TextWriter Error { get; } = error;

    public string CurrentDirectory { get; } = currentDirectory;

    public bool UseColor { get; } = useColor;

    /// <summary>
    /// The user store's folder (<c>SAGARO_HOME</c> or <c>~/.sagaro</c>), or null when the store is off for this run
    /// (<c>--no-store</c>, <c>SAGARO_NO_STORE=1</c>; tests pass their own folder or none).
    /// </summary>
    public string? StoreHome { get; } = storeHome;

    /// <summary>The user store, or null when it is off (no home, or <c>store.enabled: false</c> in its config).</summary>
    public UserStore? Store
    {
        get
        {
            if (StoreHome is null)
            {
                return null;
            }

            UserStore store = new(StoreHome);
            return store.UserSettings.StoreEnabled ? store : null;
        }
    }

    /// <summary><c>promote --pr</c>: opens the PR (git and gh; tests swap in a fake).</summary>
    public IRulePullRequests PullRequests { get; init; } = new GitHubRulePullRequests();

    /// <summary>The clock commands read the time from (tests set a fixed one).</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>The same environment with the store switched off (<c>--no-store</c>).</summary>
    public CliEnvironment WithoutStore() => new(Output, Error, CurrentDirectory, UseColor, ProtocolInput, ProtocolOutput, storeHome: null) { PullRequests = PullRequests, TimeProvider = TimeProvider };

    /// <summary>The same store, PRs and clock, writing elsewhere and working in another folder: for a command that runs another one's steps.</summary>
    public CliEnvironment With(TextWriter output, TextWriter error, string currentDirectory) => new(output, error, currentDirectory, storeHome: StoreHome) { PullRequests = PullRequests, TimeProvider = TimeProvider };

    /// <summary>serve: the JSON-RPC input (stdin unless a test passes a pipe).</summary>
    public Stream? ProtocolInput { get; } = protocolInput;

    /// <summary>serve: the JSON-RPC output (the real stdout, taken before <see cref="Console.SetOut(TextWriter)"/>).</summary>
    public Stream? ProtocolOutput { get; } = protocolOutput;

    public static CliEnvironment FromConsole(Stream? protocolOutput)
    {
        bool color = protocolOutput is null
            && !Console.IsOutputRedirected
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));
        string? storeHome = Environment.GetEnvironmentVariable("SAGARO_NO_STORE") is "1" or "true" ? null : UserStore.DefaultHome();
        return new CliEnvironment(Console.Out, Console.Error, Directory.GetCurrentDirectory(), color, protocolOutput is null ? null : Console.OpenStandardInput(), protocolOutput, storeHome);
    }

    /// <summary>
    /// <paramref name="text"/> in a colour on a terminal; the text itself always says the same thing. Colour is for what
    /// asks for action (red, yellow) or is quiet (gray); passing states stay in the default colour, so there is no green.
    /// </summary>
    public string Paint(string text, ConsoleColor color)
    {
        if (!UseColor)
        {
            return text;
        }

        string code = color switch
        {
            ConsoleColor.Red => "31",
            ConsoleColor.Yellow => "33",
            ConsoleColor.Gray => "90",
            _ => "0",
        };
        return "\u001b[" + code + "m" + text + "\u001b[0m";
    }
}
