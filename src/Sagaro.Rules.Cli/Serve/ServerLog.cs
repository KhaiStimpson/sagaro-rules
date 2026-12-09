using System.Globalization;

namespace Sagaro.Rules.Cli.Serve;

/// <summary>serve's log: timestamped lines on stderr (stdout carries the protocol).</summary>
internal sealed class ServerLog(TextWriter writer)
{
    private readonly TextWriter _writer = TextWriter.Synchronized(writer);

    public void Info(string message) => Write("info", message);

    public void Error(string message) => Write("error", message);

    private void Write(string level, string message)
    {
        try
        {
            _writer.WriteLine($"{DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)} {level}: {message}");
            _writer.Flush();
        }
        catch (ObjectDisposedException)
        {
            // stderr closed on exit.
        }
    }
}
