using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.TextManager.Interop;
using Sagaro.Rules.VisualStudio.Host.Editor;

namespace Sagaro.Rules.VisualStudio.Ide;

/// <summary>Opening files at a range, and reading the editor selection.</summary>
internal static class VsDocuments
{
    /// <summary>Opens <paramref name="path"/> and selects the zero-based LSP <paramref name="range"/> (clamped to the buffer).</summary>
    public static async Task OpenAsync(AsyncPackage package, string path, LspRange? range)
    {
        string? localPath = LocalPath.Normalize(path);
        if (localPath is null || !File.Exists(localPath))
        {
            await VsStatusBar.SetTextAsync($"Sagaro Rules: can't open {path}");
            return;
        }

        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        Guid view = range is null ? VSConstants.LOGVIEWID.Primary_guid : VSConstants.LOGVIEWID.TextView_guid;
        VsShellUtilities.OpenDocument(package, localPath, view, out _, out _, out IVsWindowFrame frame, out IVsTextView? textView);
        frame?.Show();
        if (range is null || textView is null || ErrorHandler.Failed(textView.GetBuffer(out IVsTextLines lines)))
        {
            return;
        }

        lines.GetLineCount(out int lineCount);
        EditorSpan span = range.Value.ToEditorSpan(lineCount, line =>
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return ErrorHandler.Succeeded(lines.GetLengthOfLine(line, out int length)) ? length : 0;
        });
        textView.SetSelection(span.StartLine, span.StartColumn, span.EndLine, span.EndColumn);
        textView.CenterLines(span.StartLine, 1);
    }

    /// <summary>The active editor's selected text, file and selection range (zero-based), or nulls when there is no text editor.</summary>
    public static async Task<(string? Text, string? Path, LspRange? Range)> GetSelectionAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (await AsyncServiceProvider.GlobalProvider.GetServiceAsync(typeof(SVsTextManager)) is not IVsTextManager textManager
            || ErrorHandler.Failed(textManager.GetActiveView(1, null, out IVsTextView view))
            || view is null)
        {
            return (null, null, null);
        }

        view.GetSelectedText(out string text);
        LspRange? range = null;
        if (ErrorHandler.Succeeded(view.GetSelection(out int anchorLine, out int anchorColumn, out int endLine, out int endColumn)))
        {
            LspPosition anchor = new(anchorLine, anchorColumn);
            LspPosition end = new(endLine, endColumn);
            bool forward = anchorLine < endLine || (anchorLine == endLine && anchorColumn <= endColumn);
            range = forward ? new LspRange(anchor, end) : new LspRange(end, anchor);
        }

        string? file = null;
        if (ErrorHandler.Succeeded(view.GetBuffer(out IVsTextLines lines)) && lines is IPersistFileFormat persist
            && ErrorHandler.Succeeded(persist.GetCurFile(out string current, out _)))
        {
            file = current;
        }

        return (text, file, range);
    }
}
