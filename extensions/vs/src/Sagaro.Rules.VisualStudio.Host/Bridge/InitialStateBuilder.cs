using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Server;
using Sagaro.Rules.VisualStudio.Host.Webview;

namespace Sagaro.Rules.VisualStudio.Host.Bridge;

/// <summary>A project for the UI's layer and scope pickers (bridge <c>ProjectInfo</c>).</summary>
public sealed class ProjectInfo(string name, string path)
{
    /// <summary>Assembly name, as shown to the user.</summary>
    public string Name { get; } = name;

    /// <summary>Absolute path to the .csproj (what <c>createRule</c> takes as <c>projectPath</c>).</summary>
    public string Path { get; } = path;

    /// <summary>Reads <c>listProjects</c>' result (<c>{ projects: [{ name, path }] }</c>); entries without both are skipped.</summary>
    public static IReadOnlyList<ProjectInfo> ParseList(JToken? listProjectsResult) =>
        listProjectsResult?["projects"] is JArray projects
            ? [.. projects.OfType<JObject>()
                .Where(p => p["name"]?.Type == JTokenType.String && p["path"]?.Type == JTokenType.String)
                .Select(p => new ProjectInfo((string)p["name"]!, (string)p["path"]!))]
            : [];
}

/// <summary>
/// Builds the bridge's <c>InitialState</c>: <c>{ view, theme, workspaceRoot?, projects?, server?, capabilities?, persisted? }</c>.
/// </summary>
public static class InitialStateBuilder
{
    /// <summary>The state; <paramref name="capabilities"/> (<see cref="HostCapabilities.ToJson"/>) is null until the server has initialized.</summary>
    public static JObject Build(
        JObject view,
        GaugeTheme theme,
        string? workspaceRoot,
        IEnumerable<ProjectInfo>? projects,
        ServerSnapshot? server,
        JToken? persisted,
        JObject? capabilities = null)
    {
        JObject state = new()
        {
            ["view"] = view.DeepClone(),
            ["theme"] = ThemeMapper.ToWire(theme),
        };

        if (!string.IsNullOrEmpty(workspaceRoot))
        {
            state["workspaceRoot"] = workspaceRoot;
        }

        if (projects is not null)
        {
            state["projects"] = new JArray(projects
                .Where(p => !string.IsNullOrEmpty(p.Path))
                .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .Select(p => new JObject { ["name"] = p.Name, ["path"] = p.Path }));
        }

        if (server is not null)
        {
            state["server"] = server.ToJson();
        }

        if (capabilities is not null)
        {
            state["capabilities"] = capabilities.DeepClone();
        }

        if (persisted is not null && persisted.Type is not JTokenType.Null and not JTokenType.Undefined)
        {
            state["persisted"] = persisted.DeepClone();
        }

        return state;
    }

    /// <summary>The folder paths are shown relative to: the folder holding the solution, or the folder itself.</summary>
    public static string? WorkspaceRootOf(string? workspace)
    {
        if (string.IsNullOrEmpty(workspace))
        {
            return null;
        }

        return Directory.Exists(workspace) ? workspace : System.IO.Path.GetDirectoryName(workspace);
    }
}
