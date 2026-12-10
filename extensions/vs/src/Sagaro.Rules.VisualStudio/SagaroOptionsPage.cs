using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Shell;
using Sagaro.Rules.VisualStudio.Host.Projects;

namespace Sagaro.Rules.VisualStudio;

/// <summary>Tools > Options > Sagaro Rules > General.</summary>
[Guid(PackageGuids.OptionsPageString)]
[ComVisible(true)]
public sealed class SagaroOptionsPage : DialogPage
{
    [Category("Server")]
    [DisplayName("Start the server")]
    [Description("When the Sagaro Rules server loads the solution by itself. It needs memory roughly like a build, so by default only solutions that use Sagaro Rules (a .sagaro folder) start it; the commands and tool window start it whenever they need it.")]
    [DefaultValue(AutoStartMode.WhenRulesFolderExists)]
    public AutoStartMode AutoStart { get; set; } = AutoStartMode.WhenRulesFolderExists;

    [Category("Server")]
    [DisplayName("Server path")]
    [Description("Optional. A sagaro-rules.dll (run with dotnet) or a sagaro-rules executable to use instead of the server bundled with the extension. Restart the server after changing it.")]
    [DefaultValue("")]
    public string ServerPath { get; set; } = "";
}
