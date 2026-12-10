using Newtonsoft.Json.Linq;

namespace Sagaro.Rules.VisualStudio.Host.Editor;

/// <summary>A zero-based LSP position: line and UTF-16 character.</summary>
public readonly struct LspPosition(int line, int character) : IEquatable<LspPosition>
{
    public int Line { get; } = line;

    public int Character { get; } = character;

    public static bool operator ==(LspPosition left, LspPosition right) => left.Equals(right);

    public static bool operator !=(LspPosition left, LspPosition right) => !left.Equals(right);

    public bool Equals(LspPosition other) => Line == other.Line && Character == other.Character;

    public override bool Equals(object? obj) => obj is LspPosition other && Equals(other);

    public override int GetHashCode() => (Line * 397) ^ Character;

    public override string ToString() => $"{Line}:{Character}";
}

/// <summary>A zero-based LSP range, as the protocol and the bridge send it (<c>{ start: { line, character }, end }</c>).</summary>
public readonly struct LspRange(LspPosition start, LspPosition end) : IEquatable<LspRange>
{
    public LspPosition Start { get; } = start;

    public LspPosition End { get; } = end;

    public static bool operator ==(LspRange left, LspRange right) => left.Equals(right);

    public static bool operator !=(LspRange left, LspRange right) => !left.Equals(right);

    /// <summary>Reads <c>{ start: { line, character }, end: { line, character } }</c>; null when absent or malformed.</summary>
    public static LspRange? TryParse(JToken? token)
    {
        if (token is not JObject range)
        {
            return null;
        }

        LspPosition? start = ParsePosition(range["start"]);
        LspPosition? end = ParsePosition(range["end"]);
        if (start is null || end is null)
        {
            return null;
        }

        return new LspRange(start.Value, end.Value);
    }

    /// <summary>
    /// The editor selection for this range in a buffer with <paramref name="lineCount"/> lines, where
    /// <paramref name="lineLength"/> gives a line's length without its line break. VS text views use the same zero-based
    /// line and UTF-16 column as LSP, so this only clamps (the file may have changed since the server saw it) and orders.
    /// </summary>
    public EditorSpan ToEditorSpan(int lineCount, Func<int, int> lineLength)
    {
        if (lineCount <= 0)
        {
            return new EditorSpan(0, 0, 0, 0);
        }

        (int startLine, int startColumn) = Clamp(Start, lineCount, lineLength);
        (int endLine, int endColumn) = Clamp(End, lineCount, lineLength);
        if (endLine < startLine || (endLine == startLine && endColumn < startColumn))
        {
            (startLine, startColumn, endLine, endColumn) = (endLine, endColumn, startLine, startColumn);
        }

        return new EditorSpan(startLine, startColumn, endLine, endColumn);
    }

    public bool Equals(LspRange other) => Start == other.Start && End == other.End;

    public override bool Equals(object? obj) => obj is LspRange other && Equals(other);

    public override int GetHashCode() => (Start.GetHashCode() * 397) ^ End.GetHashCode();

    public override string ToString() => $"{Start}-{End}";

    private static (int Line, int Column) Clamp(LspPosition position, int lineCount, Func<int, int> lineLength)
    {
        int line = Math.Min(Math.Max(position.Line, 0), lineCount - 1);
        int column = Math.Min(Math.Max(position.Character, 0), Math.Max(lineLength(line), 0));
        return (line, column);
    }

    private static LspPosition? ParsePosition(JToken? token)
    {
        if (token is not JObject position
            || position["line"] is not JValue { Type: JTokenType.Integer } line
            || position["character"] is not JValue { Type: JTokenType.Integer } character)
        {
            return null;
        }

        return new LspPosition((int)line, (int)character);
    }
}

/// <summary>A selection for <c>IVsTextView.SetSelection</c>: zero-based anchor line/column to end line/column.</summary>
public readonly struct EditorSpan(int startLine, int startColumn, int endLine, int endColumn) : IEquatable<EditorSpan>
{
    public int StartLine { get; } = startLine;

    public int StartColumn { get; } = startColumn;

    public int EndLine { get; } = endLine;

    public int EndColumn { get; } = endColumn;

    public static bool operator ==(EditorSpan left, EditorSpan right) => left.Equals(right);

    public static bool operator !=(EditorSpan left, EditorSpan right) => !left.Equals(right);

    public bool Equals(EditorSpan other) =>
        StartLine == other.StartLine && StartColumn == other.StartColumn && EndLine == other.EndLine && EndColumn == other.EndColumn;

    public override bool Equals(object? obj) => obj is EditorSpan other && Equals(other);

    public override int GetHashCode() => (((((StartLine * 397) ^ StartColumn) * 397) ^ EndLine) * 397) ^ EndColumn;

    public override string ToString() => $"{StartLine}:{StartColumn}-{EndLine}:{EndColumn}";
}
