using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Editor;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class LspRangeTests
{
    private static readonly string[] Lines = ["using System;", "", "class C { void M() => System.DateTime.Now; }"];

    private static EditorSpan Convert(int sl, int sc, int el, int ec) =>
        new LspRange(new LspPosition(sl, sc), new LspPosition(el, ec)).ToEditorSpan(Lines.Length, i => Lines[i].Length);

    [Fact]
    public void A_range_inside_the_buffer_maps_one_to_one() =>
        Convert(2, 23, 2, 42).ShouldBe(new EditorSpan(2, 23, 2, 42));

    [Fact]
    public void A_range_past_the_end_of_a_line_or_the_buffer_is_clamped()
    {
        Convert(2, 23, 2, 500).ShouldBe(new EditorSpan(2, 23, 2, Lines[2].Length));
        Convert(10, 0, 12, 3).ShouldBe(new EditorSpan(2, 0, 2, 3));
        Convert(1, 5, 1, 9).ShouldBe(new EditorSpan(1, 0, 1, 0));
    }

    [Fact]
    public void A_reversed_range_is_put_in_order() =>
        Convert(2, 10, 0, 3).ShouldBe(new EditorSpan(0, 3, 2, 10));

    [Fact]
    public void Negative_positions_clamp_to_zero() =>
        Convert(-1, -4, 0, 2).ShouldBe(new EditorSpan(0, 0, 0, 2));

    [Fact]
    public void An_empty_buffer_gives_the_origin() =>
        new LspRange(new LspPosition(3, 3), new LspPosition(4, 4)).ToEditorSpan(0, _ => 0).ShouldBe(new EditorSpan(0, 0, 0, 0));

    [Fact]
    public void TryParse_reads_the_protocol_shape()
    {
        LspRange? range = LspRange.TryParse(JObject.Parse("""{ "start": { "line": 1, "character": 2 }, "end": { "line": 3, "character": 4 } }"""));

        range.ShouldBe(new LspRange(new LspPosition(1, 2), new LspPosition(3, 4)));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{ "start": { "line": 1 }, "end": { "line": 3, "character": 4 } }""")]
    [InlineData("""{ "start": { "line": "1", "character": 0 }, "end": { "line": 3, "character": 4 } }""")]
    [InlineData("[]")]
    public void TryParse_rejects_malformed_ranges(string json) => LspRange.TryParse(JToken.Parse(json)).ShouldBeNull();
}

public sealed class LocalPathTests
{
    [Theory]
    [InlineData(@"C:\repo\src\A.cs", @"C:\repo\src\A.cs")]
    [InlineData("C:/repo/src/A.cs", @"C:\repo\src\A.cs")]
    [InlineData(@"C:\repo\src\..\A.cs", @"C:\repo\A.cs")]
    [InlineData("file:///C:/repo/src/A.cs", @"C:\repo\src\A.cs")]
    [InlineData("file:///c%3A/repo/My%20Project/A.cs", @"c:\repo\My Project\A.cs")]
    [InlineData(@"\\server\share\A.cs", @"\\server\share\A.cs")]
    public void Normalize_accepts_absolute_paths_and_file_URIs(string input, string expected) =>
        LocalPath.Normalize(input).ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("src/A.cs")]
    [InlineData("C:relative.cs")]
    [InlineData(@"\rooted-but-not-absolute.cs")]
    [InlineData("https://example.com/A.cs")]
    [InlineData("C:\\bad|name.cs")]
    public void Normalize_rejects_everything_else(string? input) => LocalPath.Normalize(input).ShouldBeNull();

    [Fact]
    public void AreSame_ignores_case_slashes_and_trailing_separators() =>
        LocalPath.AreSame(@"C:\Repo\A\", "c:/repo/a").ShouldBeTrue();
}
