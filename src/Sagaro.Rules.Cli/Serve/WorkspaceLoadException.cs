namespace Sagaro.Rules.Cli.Serve;

/// <summary>The workspace didn't load; requests fail with this message.</summary>
internal sealed class WorkspaceLoadException(string message) : Exception(message);
