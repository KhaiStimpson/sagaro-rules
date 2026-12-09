using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

public sealed class CompiledPatternTests
{
    [Theory]
    [InlineData("string.IsNullOrWhiteSpace($value:string$)", PatternRootKind.Invocation, "IsNullOrWhiteSpace")]
    [InlineData("System.DateTime.Now", PatternRootKind.MemberAccess, "Now")]
    [InlineData("new System.Net.Http.HttpClient()", PatternRootKind.ObjectCreation, "HttpClient")]
    [InlineData("$s$?.Trim()", PatternRootKind.ConditionalAccess, "Trim")]
    [InlineData("await $t$.ConfigureAwait(false)", PatternRootKind.Await, "ConfigureAwait")]
    [InlineData("$source$.Count() > 0", PatternRootKind.Binary, "GreaterThanExpression:Count")]
    [InlineData("0 < $source$.Count()", PatternRootKind.Binary, "GreaterThanExpression:Count")]
    [InlineData("$x$ == null", PatternRootKind.Binary, "EqualsExpression:#NullLiteralExpression")]
    [InlineData("!string.IsNullOrEmpty($s$)", PatternRootKind.Unary, "LogicalNotExpression:IsNullOrEmpty")]
    [InlineData("\"\"", PatternRootKind.Literal, "StringLiteralExpression")]
    [InlineData("$t$.Wait();", PatternRootKind.Statement, "ExpressionStatement:Wait")]
    [InlineData("if ($x$ == null) throw new System.ArgumentNullException(nameof($x$));", PatternRootKind.Statement, "IfStatement")]
    [InlineData("[System.ObsoleteAttribute]", PatternRootKind.Attribute, "Obsolete")]
    public void Given_a_supported_match_When_compiled_Then_it_is_indexed_by_root_kind_and_name(string match, PatternRootKind kind, string keyName)
    {
        Rule rule = new() { Id = "SR0001", Match = match };

        PatternCompileResult result = CompiledPattern.Compile(rule);

        CompiledPattern pattern = result.Pattern.ShouldNotBeNull();
        pattern.Kind.ShouldBe(kind);
        pattern.KeyName.ShouldBe(keyName);
    }

    [Fact]
    public void Given_a_match_with_a_typed_placeholder_When_compiled_Then_the_placeholder_becomes_an_identifier()
    {
        Rule rule = new() { Id = "SR0001", Match = "string.IsNullOrWhiteSpace($value:string$)" };

        CompiledPattern pattern = CompiledPattern.Compile(rule).Pattern.ShouldNotBeNull();

        Placeholder placeholder = pattern.Placeholders["__sr_value"];
        placeholder.Name.ShouldBe("value");
        placeholder.Type.ShouldBe("string");
    }

    [Fact]
    public void Given_a_pattern_of_only_placeholders_and_an_operator_When_compiled_Then_it_fails_with_a_reason()
    {
        Rule rule = new() { Id = "SR0001", Match = "$a$ + $b$" };

        PatternCompileResult result = CompiledPattern.Compile(rule);

        result.Pattern.ShouldBeNull();
        result.Error.ShouldNotBeNull();
    }
}
