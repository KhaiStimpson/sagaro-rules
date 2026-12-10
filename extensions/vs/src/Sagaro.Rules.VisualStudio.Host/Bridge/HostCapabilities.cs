using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Protocol;

namespace Sagaro.Rules.VisualStudio.Host.Bridge;

/// <summary>
/// The bridge's <c>HostCapabilities</c> (<c>InitialState.capabilities</c> and <c>host/capabilities</c>): which rule layers
/// the server offers. Mirrors <c>layersFromInitialize</c> in <c>extensions/webview/src/protocol/types.ts</c>.
/// </summary>
public static class HostCapabilities
{
    public const string Global = "global";
    public const string UserRepo = "userRepo";
    public const string UserProject = "userProject";
    public const string Repo = "repo";
    public const string Project = "project";

    /// <summary>Every layer, lowest precedence first (docs/store.md).</summary>
    public static IReadOnlyList<string> AllLayers { get; } = [Global, UserRepo, UserProject, Repo, Project];

    /// <summary>What a v1 server, or one with the store off, offers.</summary>
    public static IReadOnlyList<string> RepoLayers { get; } = [Repo, Project];

    /// <summary>
    /// The layers the server offers: <c>capabilities.layers</c> from a v2 server with the store on (known names only, in
    /// precedence order), else repo and project.
    /// </summary>
    public static IReadOnlyList<string> LayersOf(InitializeResult result)
    {
        if (result.ProtocolVersion < 2 || !result.Capabilities.StoreLayers || result.Capabilities.Layers is not { Count: > 0 } offered)
        {
            return RepoLayers;
        }

        List<string> known = [.. AllLayers.Where(l => offered.Contains(l, StringComparer.Ordinal))];
        return known.Count > 0 ? known : RepoLayers;
    }

    /// <summary><c>{ storeLayers, layers }</c> for the UI; null before the server has initialized.</summary>
    public static JObject? ToJson(InitializeResult? result)
    {
        if (result is null)
        {
            return null;
        }

        IReadOnlyList<string> layers = LayersOf(result);
        return new JObject
        {
            ["storeLayers"] = layers.Contains(Global) || layers.Contains(UserRepo) || layers.Contains(UserProject),
            ["layers"] = new JArray(layers),
        };
    }
}
