namespace Sagaro.Rules.Cli;

/// <summary>
/// Where a command reads and writes: the console in the real tool, string writers and a temp folder in tests.
/// Colour is only used on a real terminal without <c>NO_COLOR</c>, and never carries meaning on its own.
/// </summary>
internal sealed class CliEnvironment
{
    public CliEnvironment(TextWriter output, TextWriter error, string currentDirectory, bool useColor = false, Stream? protocolInput = null, Stream? protocolOutput = null)
    {
        Output = output;
        Error = error;
        CurrentDirectory = currentDirectory;
        UseColor = useColor;
        ProtocolInput = protocolInput;
        ProtocolOutput = protocolOutput;
    }

    public TextWriter Output { get; }

    public TextWriter Error { get; }

    public string CurrentDirectory { get; }

    public bool UseColor { get; }

    /// <summary>serve: the JSON-RPC input (stdin unless a test passes a pipe).</summary>
    public Stream? ProtocolInput { get; }

    /// <summary>serve: the JSON-RPC output (the real stdout, taken before <see cref="Console.SetOut(TextWriter)"/>).</summary>
    public Stream? ProtocolOutput { get; }

    public static CliEnvironment FromConsole(Stream? protocolOutput)
    {
        bool color = protocolOutput is null
            && !Console.IsOutputRedirected
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));
        return new CliEnvironment(Console.Out, Console.Error, Directory.GetCurrentDirectory(), color, protocolOutput is null ? null : Console.OpenStandardInput(), protocolOutput);
    }

    /// <summary><paramref name="text"/> in a colour on a terminal; the text itself always says the same thing.</summary>
    public string Paint(string text, ConsoleColor color)
    {
        if (!UseColor)
        {
            return text;
        }

        string code = color switch
        {
            ConsoleColor.Red => "31",
            ConsoleColor.Green => "32",
            ConsoleColor.Yellow => "33",
            ConsoleColor.Gray => "90",
            _ => "0",
        };
        return "\u001b[" + code + "m" + text + "\u001b[0m";
    }
}
