using Newtonsoft.Json.Linq;

namespace Sagaro.Rules.VisualStudio.Host.Bridge;

/// <summary><c>ViewState</c> values for <c>InitialState.view</c> and <c>host/navigate</c>.</summary>
public static class Views
{
    public const string RuleEditorCaption = "Sagaro Rules: Rule Editor";

    public const string SuggestionsCaption = "Sagaro Rules: Suggestions";

    /// <summary><c>{ view: "discovery" }</c>.</summary>
    public static JObject Discovery() => new() { ["view"] = "discovery" };

    /// <summary><c>{ view: "ruleEditor", mode: "create" }</c>: a blank rule.</summary>
    public static JObject CreateRule() => new() { ["view"] = "ruleEditor", ["mode"] = "create" };

    /// <summary>
    /// "Create Rule from Selection": the editor in create mode with the selected code as the starting example. The
    /// selection goes in <c>before</c> (the "From an example" Before box) and in the draft's <c>examples.bad</c>, which
    /// the current rule form already shows. <c>before</c> is an addition to the bridge's <c>RuleEditorView</c>; a UI that
    /// doesn't know it ignores it.
    /// </summary>
    public static JObject CreateRuleFromSelection(string selection, string? sourcePath)
    {
        JObject view = CreateRule();
        string trimmed = TrimSelection(selection);
        if (trimmed.Length == 0)
        {
            return view;
        }

        view["draft"] = new JObject { ["examples"] = new JObject { ["bad"] = trimmed } };
        view["before"] = trimmed;
        if (!string.IsNullOrEmpty(sourcePath))
        {
            view["sourcePath"] = sourcePath;
        }

        return view;
    }

    /// <summary>The tool window caption for a view.</summary>
    public static string CaptionOf(JObject view) =>
        (string?)view["view"] == "discovery" ? SuggestionsCaption : RuleEditorCaption;

    /// <summary>Drops trailing whitespace and the common indentation, so a selected block reads as written.</summary>
    public static string TrimSelection(string selection)
    {
        string[] lines = selection.Replace("\r\n", "\n").Split('\n');
        int indent = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart(' ', '\t').Length).DefaultIfEmpty(0).Min();
        IEnumerable<string> dedented = lines.Select(l => (l.Length >= indent ? l.Substring(indent) : l.TrimStart(' ', '\t')).TrimEnd());
        return string.Join("\n", dedented).Trim('\n');
    }
}
