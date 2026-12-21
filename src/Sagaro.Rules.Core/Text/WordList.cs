namespace Sagaro.Rules.Core.Text;

/// <summary>Lists as a sentence has them: <c>A</c>, <c>A and B</c>, <c>A, B and C</c>.</summary>
internal static class WordList
{
    public static string And(IReadOnlyList<string> items) => Join(items, " and ");

    public static string Or(IReadOnlyList<string> items) => Join(items, " or ");

    private static string Join(IReadOnlyList<string> items, string last) =>
        items.Count < 2 ? string.Concat(items) : string.Join(", ", items.Take(items.Count - 1)) + last + items[items.Count - 1];
}
