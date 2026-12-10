using System.ComponentModel.Design;
using System.Text;
using Microsoft;
using Microsoft.VisualStudio.Shell;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Projects;
using Sagaro.Rules.VisualStudio.Host.Schema;
using Sagaro.Rules.VisualStudio.Ide;

namespace Sagaro.Rules.VisualStudio;

/// <summary>Extensions > Sagaro Rules, and the editor context menu's Sagaro Rules > Create Rule from Selection….</summary>
internal static class SagaroCommands
{
    public static async Task InitializeAsync(SagaroRulesPackage package)
    {
        await package.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
        OleMenuCommandService? commands = await package.GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
        Assumes.Present(commands);

        Add(commands, PackageIds.CreateRuleFromSelection, package, CreateRuleFromSelectionAsync);
        Add(commands, PackageIds.CreateRule, package, p => p.ShowViewAsync(Views.CreateRule()));
        Add(commands, PackageIds.ShowSuggestions, package, p => p.ShowViewAsync(Views.Discovery()));
        Add(commands, PackageIds.RestartServer, package, p => p.Server.RestartAsync());
        Add(commands, PackageIds.ReloadProjects, package, ReloadProjectsAsync);
        Add(commands, PackageIds.AddSchemaLines, package, AddSchemaLinesAsync);
        Add(commands, PackageIds.ShowOutput, package, p => p.Log.ShowAsync());
    }

    private static void Add(OleMenuCommandService commands, int id, SagaroRulesPackage package, Func<SagaroRulesPackage, Task> run)
    {
        OleMenuCommand command = new(
            (_, _) => package.JoinableTaskFactory.RunAsync(() => run(package)).Task.FileAndForget($"SagaroRules/Command{id:X}"),
            new CommandID(PackageGuids.CommandSet, id));
        commands.AddCommand(command);
    }

    /// <summary>The selection goes into the editor's "Before" box (and the bad example), as in VS Code.</summary>
    private static async Task CreateRuleFromSelectionAsync(SagaroRulesPackage package)
    {
        (string? text, string? path) = await VsDocuments.GetSelectionAsync();
        await package.ShowViewAsync(Views.CreateRuleFromSelection(text ?? "", path));
    }

    /// <summary>
    /// Touches every project file in the solution so the project system re-reads the .sagaro/rules globs, then
    /// restarts the server so it reloads the projects too.
    /// </summary>
    private static async Task ReloadProjectsAsync(SagaroRulesPackage package)
    {
        IReadOnlyList<ProjectInfo> projects = await VsSolution.GetProjectsAsync();
        IReadOnlyList<string> touched = await package.Server.Touch.TouchAsync(projects.Select(p => p.Path));
        await VsStatusBar.SetTextAsync($"Sagaro Rules: reloading {touched.Count} project(s)");
        await package.Server.RestartAsync();
    }

    /// <summary>Adds the yaml-language-server schema line to rule files that lack it (completion and validation in VS's YAML editor).</summary>
    private static async Task AddSchemaLinesAsync(SagaroRulesPackage package)
    {
        string? workspace = await VsSolution.GetWorkspaceAsync();
        if (workspace is null)
        {
            await VsStatusBar.SetTextAsync("Sagaro Rules: open a solution first.");
            return;
        }

        await TaskScheduler.Default;
        string root = Directory.Exists(workspace) ? workspace : Path.GetDirectoryName(workspace)!;
        string? repoRules = AutoStartPolicy.FindRulesFolderAbove(root, new DiskDirectoryProbe());
        string start = repoRules is null ? root : Path.GetDirectoryName(repoRules) ?? root;
        int changed = 0;
        foreach (string file in SchemaModeline.FindRuleFiles(start))
        {
            string text = File.ReadAllText(file);
            string updated = SchemaModeline.Add(text);
            if (updated != text)
            {
                File.WriteAllText(file, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                package.Log.WriteLine($"Added the schema line to {file}");
                changed++;
            }
        }

        await VsStatusBar.SetTextAsync(changed == 0
            ? "Sagaro Rules: every rule file already has the schema line."
            : $"Sagaro Rules: added the schema line to {changed} rule file(s).");
    }
}
