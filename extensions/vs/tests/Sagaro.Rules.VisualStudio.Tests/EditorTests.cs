using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Editor;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class LspRangeTests
{
    private static readonly string[] Lines = ["using System;", "", "class C { void M() => System.DateTime.Now; }"];

    [Theory]
    [InlineData("inside the buffer", 2, 23, 2, 42, 2, 23, 2, 42)]
    [InlineData("past the end of a line", 2, 23, 2, 500, 2, 23, 2, 44)]
    [InlineData("past the end of the buffer", 10, 0, 12, 3, 2, 0, 2, 3)]
    [InlineData("on an empty line", 1, 5, 1, 9, 1, 0, 1, 0)]
    [InlineData("reversed", 2, 10, 0, 3, 0, 3, 2, 10)]
    [InlineData("negative", -1, -4, 0, 2, 0, 0, 0, 2)]
    public void Given_a_range_When_converted_Then_the_span_is_ordered_and_clamped_to_the_buffer(
        string range, int startLine, int startCharacter, int endLine, int endCharacter, int spanStartLine, int spanStartColumn, int spanEndLine, int spanEndColumn) =>
        new LspRange(new LspPosition(startLine, startCharacter), new LspPosition(endLine, endCharacter))
            .ToEditorSpan(Lines.Length, i => Lines[i].Length)
            .ShouldBe(new EditorSpan(spanStartLine, spanStartColumn, spanEndLine, spanEndColumn), range);

    [Fact]
    public void Given_an_empty_buffer_When_a_range_is_converted_Then_the_span_is_the_origin() =>
        new LspRange(new LspPosition(3, 3), new LspPosition(4, 4)).ToEditorSpan(0, _ => 0).ShouldBe(new EditorSpan(0, 0, 0, 0));

    [Fact]
    public void Given_the_protocol_shape_When_parsed_Then_it_is_that_range()
    {
        LspRange? range = LspRange.TryParse(JObject.Parse("""{ "start": { "line": 1, "character": 2 }, "end": { "line": 3, "character": 4 } }"""));

        range.ShouldBe(new LspRange(new LspPosition(1, 2), new LspPosition(3, 4)));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{ "start": { "line": 1 }, "end": { "line": 3, "character": 4 } }""")]
    [InlineData("""{ "start": { "line": "1", "character": 0 }, "end": { "line": 3, "character": 4 } }""")]
    [InlineData("[]")]
    public void Given_a_malformed_range_When_parsed_Then_it_is_null(string json) => LspRange.TryParse(JToken.Parse(json)).ShouldBeNull();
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
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("src/A.cs", null)]
    [InlineData("C:relative.cs", null)]
    [InlineData(@"\rooted-but-not-absolute.cs", null)]
    [InlineData("https://example.com/A.cs", null)]
    [InlineData("C:\\bad|name.cs", null)]
    public void Given_a_path_When_normalized_Then_only_absolute_paths_and_file_URIs_are_accepted(string? input, string? expected) =>
        LocalPath.Normalize(input).ShouldBe(expected);

    [Fact]
    public void Given_paths_that_differ_in_case_slashes_and_trailing_separator_When_compared_Then_they_are_the_same() =>
        LocalPath.AreSame(@"C:\Repo\A\", "c:/repo/a").ShouldBeTrue();
}
