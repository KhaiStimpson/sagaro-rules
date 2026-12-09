namespace Sagaro.Rules.Cli.Serve;

/// <summary>The workspace didn't load; requests fail with this message.</summary>
internal sealed class WorkspaceLoadException : Exception
{
    public WorkspaceLoadException()
    {
    }

    public WorkspaceLoadException(string message)
        : base(message)
    {
    }

    public WorkspaceLoadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
