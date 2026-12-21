using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;

namespace Sagaro.Rules.VisualStudio.Host.Projects;

/// <summary>What the host keeps for the page while a solution is open.</summary>
public sealed class SolutionState
{
    private JToken? _persisted;

    /// <summary>The projects the server analyzes (<c>listProjects</c>), once the workspace has loaded; null before.</summary>
    public IReadOnlyList<ProjectInfo>? Projects { get; set; }

    /// <summary>The webview's <c>setState</c> value; it comes back as <c>InitialState.persisted</c>.</summary>
    public JToken? Persisted
    {
        get => _persisted;
        set => _persisted = value?.DeepClone();
    }

    /// <summary>The next solution's page mustn't open with this one's projects or half-written rule.</summary>
    public void Forget()
    {
        Projects = null;
        Persisted = null;
    }
}
