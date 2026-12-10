using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Shell.TableControl;
using Microsoft.VisualStudio.Shell.TableManager;
using Sagaro.Rules.VisualStudio.Host.Editor;

namespace Sagaro.Rules.VisualStudio.Ide;

/// <summary>Reads the Error List's selection: which Sagaro rule the selected diagnostic came from.</summary>
internal static class VsErrorList
{
    /// <summary>
    /// The rule id (SR0001–SR4999) of the first selected Error List entry that is a Sagaro rule's diagnostic, from its
    /// code or, for a store rule, the id its message ends with. Null when nothing selected is one.
    /// </summary>
    public static string? SelectedRuleId(IServiceProvider services)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (services.GetService(typeof(SVsErrorList)) is not IErrorList errorList)
        {
            return null;
        }

        foreach (ITableEntryHandle entry in errorList.TableControl.SelectedEntries)
        {
            entry.TryGetValue(StandardTableKeyNames.ErrorCode, out object? code);
            entry.TryGetValue(StandardTableKeyNames.Text, out object? text);
            string? id = SagaroDiagnostic.RuleIdOf(code as string, text as string);
            if (id is not null)
            {
                return id;
            }
        }

        return null;
    }
}
