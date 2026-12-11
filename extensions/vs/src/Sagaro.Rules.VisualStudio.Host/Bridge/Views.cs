using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Editor;

namespace Sagaro.Rules.VisualStudio.Host.Bridge;

/// <summary><c>ViewState</c> values for <c>InitialState.view</c> and <c>host/navigate</c>.</summary>
public static class Views
{
    // View names match the webview headings and the VS Code panel titles; tool-window captions keep the product
    // prefix because they share space with Solution Explorer.
    public const string CaptionPrefix = "Sagaro Rules: ";

    public const string NewRuleCaption = CaptionPrefix + "New rule";

    public const string SuggestionsCaption = CaptionPrefix + "Rule suggestions";

    public const string RulesCaption = CaptionPrefix + "Rules";

    /// <summary><c>{ view: "discovery" }</c>.</summary>
    public static JObject Discovery() => new() { ["view"] = "discovery" };

    /// <summary>
    /// <c>{ view: "rules", focus? }</c>: every rule with its layer and whether it runs, highlighting <paramref name="focus"/>
    /// (a rule id, e.g. from the Error List) when given.
    /// </summary>
    public static JObject Rules(string? focus = null)
    {
        JObject view = new() { ["view"] = "rules" };
        if (!string.IsNullOrWhiteSpace(focus))
        {
            view["focus"] = focus!.Trim();
        }

        return view;
    }

    /// <summary><c>{ view: "ruleEditor", mode: "create" }</c>: a blank rule.</summary>
    public static JObject CreateRule() => new() { ["view"] = "ruleEditor", ["mode"] = "create" };

    /// <summary>
    /// "Create Rule from Selection" (webview README, "Views"): the editor in create mode with the selected code in the
    /// "From an example" Before box (<c>example.before</c>) and its place in the document (<c>example.context</c>, sent
    /// with <c>inferRule</c> so placeholders get real names and types). <paramref name="generalized"/> is
    /// <c>generalizeSelection</c>'s draft when the server has that method; without it the selection becomes the draft's
    /// bad example.
    /// </summary>
    public static JObject CreateRuleFromSelection(string selection, string? sourcePath, LspPosition? position, JObject? generalized = null)
    {
        JObject view = CreateRule();
        string trimmed = TrimSelection(selection);
        if (trimmed.Length == 0)
        {
            return view;
        }

        view["draft"] = generalized is not null
            ? generalized.DeepClone()
            : new JObject { ["examples"] = new JObject { ["bad"] = trimmed } };
        JObject example = new() { ["before"] = trimmed };
        if (!string.IsNullOrEmpty(sourcePath) && position is not null)
        {
            example["context"] = new JObject
            {
                ["path"] = sourcePath,
                ["position"] = new JObject { ["line"] = position.Value.Line, ["character"] = position.Value.Character },
            };
        }

        view["example"] = example;
        return view;
    }
    /// <summary>The tool window caption for a view.</summary>
    public static string CaptionOf(JObject view) => (string?)view["view"] switch
    {
        "discovery" => SuggestionsCaption,
        "rules" => RulesCaption,
        _ when (string?)view["mode"] == "edit" => CaptionPrefix + "Edit " + EditedName(view),
        _ => NewRuleCaption,
    };

    /// <summary>The rule an edit view is for: the draft's id, else the rule file's name (as the VS Code panel title).</summary>
    private static string EditedName(JObject view)
    {
        string? id = (string?)view["draft"]?["id"];
        if (!string.IsNullOrWhiteSpace(id))
        {
            return id!;
        }

        string? path = (string?)view["rulePath"];
        return string.IsNullOrWhiteSpace(path) ? "rule" : System.IO.Path.GetFileName(path);
    }

    /// <summary>Drops trailing whitespace and the common indentation, so a selected block reads as written.</summary>
    public static string TrimSelection(string selection)
    {
        string[] lines = selection.Replace("\r\n", "\n").Split('\n');
        int indent = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart(' ', '\t').Length).DefaultIfEmpty(0).Min();
        IEnumerable<string> dedented = lines.Select(l => (l.Length >= indent ? l.Substring(indent) : l.TrimStart(' ', '\t')).TrimEnd());
        return string.Join("\n", dedented).Trim('\n');
    }
}
