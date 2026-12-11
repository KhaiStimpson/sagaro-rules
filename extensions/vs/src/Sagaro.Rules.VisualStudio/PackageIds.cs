namespace Sagaro.Rules.VisualStudio;

/// <summary>GUIDs. Keep in step with SagaroRules.vsct and source.extension.vsixmanifest.</summary>
internal static class PackageGuids
{
    public const string PackageString = "e62c2239-0647-4ac3-a5d3-b00fad32a693";
    public const string CommandSetString = "fe5ae181-30e5-4c97-b45e-ceb3e528564e";
    public const string ToolWindowString = "5594a149-22f1-424d-9159-1c3ef00aec13";
    public const string OutputPaneString = "34992ac6-167a-4655-99be-2eedcbdedb17";
    public const string OptionsPageString = "43d87d7c-6339-4fdc-8de0-410b63fceeb4";

    public static readonly Guid CommandSet = new(CommandSetString);
    public static readonly Guid OutputPane = new(OutputPaneString);
}

/// <summary>Command ids. Keep in step with SagaroRules.vsct.</summary>
internal static class PackageIds
{
    public const int CreateRuleFromSelection = 0x0100;
    public const int CreateRule = 0x0101;
    public const int ShowSuggestions = 0x0102;
    public const int RestartServer = 0x0103;
    public const int ReloadProjects = 0x0104;
    public const int AddSchemaLines = 0x0105;
    public const int ShowOutput = 0x0106;
    public const int ShowRules = 0x0107;
    public const int ShowRuleFromErrorList = 0x0108;
    public const int OpenSettings = 0x0109;
}
