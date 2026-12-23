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
#pragma warning disable SR5000 // The timestamp of a log line: the real time is the point, and nothing decides on it.
            _writer.WriteLine($"{DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)} {level}: {message}");
#pragma warning restore SR5000
            _writer.Flush();
        }
        catch (ObjectDisposedException)
        {
            // stderr closed on exit.
        }
    }
}
