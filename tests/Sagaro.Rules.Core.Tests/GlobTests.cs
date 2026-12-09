using Sagaro.Rules.Core.Scoping;

namespace Sagaro.Rules.Core.Tests;

public sealed class GlobTests
{
    private static Glob Parse(string pattern)
    {
        Glob.TryParse(pattern, out Glob? glob, out string? error).ShouldBeTrue(error);
        return glob!;
    }

    [Theory]
    [InlineData("src/**", "src/Orders/OrderService.cs")]
    [InlineData("src/**", "src")]
    [InlineData("**/Generated/**", "Generated/Api.cs")]
    [InlineData("**/Generated/**", "src/App/Generated/Api.cs")]
    [InlineData("**/*.Designer.cs", "Forms/Main.Designer.cs")]
    [InlineData("**/*.Designer.cs", "Main.Designer.cs")]
    [InlineData("src/**/*.cs", "src/A.cs")]
    [InlineData("src/**/*.cs", "src/x/y/A.cs")]
    [InlineData("*.cs", "Program.cs")]
    [InlineData("Order?.cs", "Orders.cs")]
    [InlineData("Contoso.Domain*", "Contoso.Domain.Tests")]
    [InlineData("SRC/**", "src/a.cs")]
    [InlineData("**", "any/thing.cs")]
    public void Given_a_glob_When_a_matching_path_is_tested_Then_it_matches(string pattern, string path)
    {
        Glob glob = Parse(pattern);

        glob.IsMatch(path).ShouldBeTrue();
    }

    [Theory]
    [InlineData("src/**", "tests/A.cs")]
    [InlineData("src/**", "srcx/A.cs")]
    [InlineData("*.cs", "src/Program.cs")]
    [InlineData("Order?.cs", "Order.cs")]
    [InlineData("**/Generated/**", "src/NotGenerated/Api.cs")]
    [InlineData("src/*.cs", "src/x/A.cs")]
    public void Given_a_glob_When_a_non_matching_path_is_tested_Then_it_does_not_match(string pattern, string path)
    {
        Glob glob = Parse(pattern);

        glob.IsMatch(path).ShouldBeFalse();
    }

    [Fact]
    public void Given_a_path_with_backslashes_When_tested_Then_they_count_as_slashes()
    {
        Glob glob = Parse("src/**/*.cs");

        glob.IsMatch(@"src\Orders\A.cs").ShouldBeTrue();
    }

    [Theory]
    [InlineData("", "it is empty")]
    [InlineData("/src/**", "it is an absolute path")]
    [InlineData("C:/src/**", "it is an absolute path")]
    [InlineData("src//a", "it has an empty folder name (//)")]
    [InlineData("{a,b}/**", "[ ], { } and ! aren't supported")]
    public void Given_an_unsupported_glob_When_parsed_Then_it_fails_with_a_reason(string pattern, string reason)
    {
        bool parsed = Glob.TryParse(pattern, out _, out string? error);

        parsed.ShouldBeFalse();
        error.ShouldBe(reason);
    }
}
