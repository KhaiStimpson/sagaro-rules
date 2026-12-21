namespace Sagaro.Rules.VisualStudio.Host.Projects;

/// <summary>The folder of a workspace: the one holding the solution, or the workspace itself when a folder is open.</summary>
public static class WorkspaceFolder
{
    public static string? Of(string? workspace) => Of(workspace, new DiskDirectoryProbe());

    /// <summary>Null when nothing is open, or when <paramref name="workspace"/> has no folder.</summary>
    public static string? Of(string? workspace, IDirectoryProbe probe)
    {
        if (string.IsNullOrEmpty(workspace))
        {
            return null;
        }

        return probe.DirectoryExists(workspace!) ? workspace : Path.GetDirectoryName(workspace);
    }
}
