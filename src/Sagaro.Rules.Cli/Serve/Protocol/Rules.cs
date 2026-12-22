namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ createRule.</summary>
internal sealed class CreateRuleParams
{
    public RuleDraftDto Draft { get; set; } = new();

    /// <summary>repo | project, or (protocol 2) global | userRepo | userProject.</summary>
    public string Layer { get; set; } = "repo";

    /// <summary>The csproj for a project or user project rule; null otherwise.</summary>
    public string? ProjectPath { get; set; }

    /// <summary>Return the file without writing it.</summary>
    public bool? DryRun { get; set; }
}

/// <summary>← createRule.</summary>
internal sealed class CreateRuleResult
{
    public string Id { get; set; } = "";

    public string Path { get; set; } = "";

    public string Content { get; set; } = "";

    /// <summary>csproj files the rule applies to: touch them so the IDE picks the new file up.</summary>
    public List<string> ProjectsToReload { get; set; } = [];
}

/// <summary>← listRules.</summary>
internal sealed class ListRulesResult
{
    public List<RuleSummary> Rules { get; set; } = [];

    public List<RuleFileError> Errors { get; set; } = [];
}

/// <summary>One rule file and where it applies.</summary>
internal sealed class RuleSummary
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public string Severity { get; set; } = "";

    public string Path { get; set; } = "";

    /// <summary>global | userRepo | userProject (the user store; protocol 2) | pack | repo | project.</summary>
    public string Layer { get; set; } = "";

    /// <summary>The rule pack (NuGet package id) the rule came in; null at every other layer.</summary>
    public string? Pack { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>match | require | forbid.</summary>
    public string? Kind { get; set; }

    /// <summary>Projects where this file is the effective rule.</summary>
    public List<string>? Projects { get; set; }

    /// <summary>Rule files that win over this one (same id, more specific layer).</summary>
    public List<string>? OverriddenBy { get; set; }

    /// <summary>Protocol 2: for a store rule an in-repo rule hides (same id, or the same rule), that rule's file.</summary>
    public string? ShadowedBy { get; set; }

    /// <summary>For a file that only switches an inherited rule on (<c>id</c> and <c>enabled: true</c>): that rule's file.</summary>
    public string? TurnsOn { get; set; }
}

/// <summary>A problem in a rule file.</summary>
internal sealed class RuleFileError
{
    public string Path { get; set; } = "";

    public string Message { get; set; } = "";

    /// <summary>1-based.</summary>
    public int? Line { get; set; }

    /// <summary>error | warning.</summary>
    public string? Severity { get; set; }
}

/// <summary>→ readRule: a rule file to edit.</summary>
internal sealed class ReadRuleParams
{
    public string Path { get; set; } = "";
}

/// <summary>← readRule: the rule as a draft (send it back to createRule with its id to save), and where it lives.</summary>
internal sealed class ReadRuleResult
{
    public RuleDraftDto Draft { get; set; } = new();

    /// <summary>repo | project, or (protocol 2) global | userRepo | userProject.</summary>
    public string Layer { get; set; } = "repo";

    /// <summary>The csproj for a project rule; null for a repo rule.</summary>
    public string? ProjectPath { get; set; }

    /// <summary>Problems in the file (it may still load).</summary>
    public List<ProtocolError> Errors { get; set; } = [];
}

/// <summary>→ validateRule: parse and compile a draft.</summary>
internal sealed class ValidateRuleParams
{
    public RuleDraftDto Rule { get; set; } = new();
}

/// <summary>← validateRule.</summary>
internal sealed class ValidateRuleResult
{
    /// <summary>No errors (warnings allowed).</summary>
    public bool Valid { get; set; }

    public List<ProtocolError> Errors { get; set; } = [];

    public List<ProtocolError> Warnings { get; set; } = [];

    /// <summary>The rule file the draft becomes.</summary>
    public string Content { get; set; } = "";
}

/// <summary>→ runExamples: test a draft's examples.</summary>
internal sealed class RunExamplesParams
{
    public RuleDraftDto Rule { get; set; } = new();

    /// <summary>Compile against this project (default: the first one the rule applies to).</summary>
    public string? ProjectPath { get; set; }
}

/// <summary>← runExamples.</summary>
internal sealed class RunExamplesResult
{
    /// <summary>passed | failed | skipped.</summary>
    public string Status { get; set; } = "";

    public List<string> Reasons { get; set; } = [];

    public string Project { get; set; } = "";

    /// <summary>Problems in the draft itself.</summary>
    public List<ProtocolError> Errors { get; set; } = [];
}
