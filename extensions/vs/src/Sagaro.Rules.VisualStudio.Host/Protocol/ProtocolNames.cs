namespace Sagaro.Rules.VisualStudio.Host.Protocol;

/// <summary>
/// Method and notification names of the <c>sagaro-rules serve</c> protocol v1 and of the webview bridge.
/// Mirrors <c>extensions/webview/src/protocol/methods.ts</c> and <c>extensions/webview/src/bridge/messages.ts</c>.
/// </summary>
public static class ProtocolNames
{
    public const int ProtocolVersion = 1;

    public const string ClientName = "vs";

    // Host → server only (the UI never sends these).
    public const string Initialize = "initialize";
    public const string Shutdown = "shutdown";
    public const string Exit = "exit";

    // Server requests the UI may send through the host.
    public const string PreviewMatches = "previewMatches";
    public const string InferRule = "inferRule";
    public const string Discover = "discover";
    public const string DismissSuggestion = "dismissSuggestion";
    public const string CreateRule = "createRule";
    public const string ListRules = "listRules";
    public const string GeneralizeSelection = "generalizeSelection";
    public const string RunExamples = "runExamples";
    public const string ValidateRule = "validateRule";
    public const string ListProjects = "listProjects";
    public const string ReadRule = "readRule";

    // Server → client notifications, forwarded to the UI unchanged.
    public const string Progress = "sagaro/progress";
    public const string WorkspaceLoaded = "sagaro/workspaceLoaded";
    public const string SolutionChanged = "sagaro/solutionChanged";
    public const string RulesChanged = "sagaro/rulesChanged";

    // Requests the host answers itself.
    public const string GetInitialState = "getInitialState";
    public const string RestartServer = "restartServer";

    // UI → host notifications.
    public const string Ready = "ready";
    public const string OpenLocation = "openLocation";
    public const string ShowInfo = "showInfo";
    public const string SetState = "setState";

    // Host → UI notifications.
    public const string HostServerStatus = "host/serverStatus";
    public const string HostThemeChanged = "host/themeChanged";
    public const string HostNavigate = "host/navigate";

    /// <summary>Requests forwarded to the server unchanged.</summary>
    public static IReadOnlyList<string> ServerMethods { get; } =
        [PreviewMatches, InferRule, Discover, DismissSuggestion, CreateRule, ListRules, GeneralizeSelection, RunExamples, ValidateRule, ListProjects, ReadRule];

    /// <summary>Notifications the server sends; the host forwards them to the UI.</summary>
    public static IReadOnlyList<string> ServerNotifications { get; } =
        [Progress, WorkspaceLoaded, SolutionChanged, RulesChanged];

    public static bool IsServerMethod(string method) => ServerMethods.Contains(method, StringComparer.Ordinal);
}
