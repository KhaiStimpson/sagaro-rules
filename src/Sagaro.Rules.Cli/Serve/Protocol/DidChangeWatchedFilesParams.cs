namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>sagaro/didChangeWatchedFiles (client → server): files changed on disk.</summary>
internal sealed class DidChangeWatchedFilesParams
{
    public List<FileChange> Changes { get; set; } = [];
}
