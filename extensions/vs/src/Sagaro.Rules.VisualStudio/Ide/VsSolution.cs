using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Projects;

namespace Sagaro.Rules.VisualStudio.Ide;

/// <summary>The open solution: its path (the server's workspace) and its projects.</summary>
internal static class VsSolution
{
    /// <summary>The .sln/.slnx path, the folder in Open Folder mode, or null when nothing is open.</summary>
    public static async Task<string?> GetWorkspaceAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (await AsyncServiceProvider.GlobalProvider.GetServiceAsync(typeof(SVsSolution)) is not IVsSolution solution
            || ErrorHandler.Failed(solution.GetSolutionInfo(out string? directory, out string? file, out _)))
        {
            return null;
        }

        if (!string.IsNullOrEmpty(file) && File.Exists(file))
        {
            return file;
        }

        return !string.IsNullOrEmpty(directory) && Directory.Exists(directory) ? directory!.TrimEnd('\\') : null;
    }

    /// <summary>Loaded C#/VB/F# projects: assembly name (falling back to the file name) and project file.</summary>
    public static async Task<IReadOnlyList<ProjectInfo>> GetProjectsAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        List<ProjectInfo> projects = [];
        if (await AsyncServiceProvider.GlobalProvider.GetServiceAsync(typeof(SVsSolution)) is not IVsSolution solution)
        {
            return projects;
        }

        Guid any = Guid.Empty;
        if (ErrorHandler.Failed(solution.GetProjectEnum((uint)__VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION, ref any, out IEnumHierarchies hierarchies)))
        {
            return projects;
        }

        IVsHierarchy[] batch = new IVsHierarchy[1];
        while (hierarchies.Next(1, batch, out uint fetched) == VSConstants.S_OK && fetched == 1)
        {
            IVsHierarchy hierarchy = batch[0];
            if (hierarchy is not IVsProject project
                || ErrorHandler.Failed(project.GetMkDocument((uint)VSConstants.VSITEMID.Root, out string? path))
                || !ProjectTouchBatcher.IsProjectFile(path))
            {
                continue;
            }

            string name = Path.GetFileNameWithoutExtension(path);
            if (hierarchy is IVsBuildPropertyStorage storage
                && ErrorHandler.Succeeded(storage.GetPropertyValue("AssemblyName", null, (uint)_PersistStorageType.PST_PROJECT_FILE, out string? assemblyName))
                && !string.IsNullOrWhiteSpace(assemblyName))
            {
                name = assemblyName!;
            }

            projects.Add(new ProjectInfo(name, path!));
        }

        return projects;
    }
}
