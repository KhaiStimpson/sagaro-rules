using Sagaro.Rules.VisualStudio.Host.Server;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class ServerLocatorTests
{
    private const string Extension = @"C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\Extensions\sagaro";
    private const string Bundled = Extension + @"\server\sagaro-rules.dll";
    private const string Dotnet = @"C:\Program Files\dotnet\dotnet.exe";
    private const string DefaultPath = @"C:\Windows;C:\Program Files\dotnet";
    private const string ConfiguredDll = @"D:\dev\sagaro-rules.dll";
    private const string ConfiguredExe = @"D:\tools\sagaro-rules.exe";
    private const string Tool = @"C:\Users\me\.dotnet\tools\sagaro-rules.exe";

    private static ServerLocatorInputs Inputs(string? configured = null, string? path = DefaultPath, string? dotnetRoot = null) => new()
    {
        ConfiguredPath = configured,
        BundledServerDirectory = Extension + @"\server",
        WorkingDirectory = @"C:\repo",
        PathVariable = path,
        DotnetRoot = dotnetRoot,
        ProgramFiles = @"C:\Program Files",
    };

    private static Func<string, bool> Existing(params string[] files) =>
        f => files.Contains(f, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Given_the_bundled_server_Then_it_runs_with_dotnet_serve_in_the_solution_folder()
    {
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(), Existing(Bundled, Dotnet));

        ServerLaunchSpec spec = result.Spec.ShouldNotBeNull();
        spec.FileName.ShouldBe(Dotnet);
        spec.Arguments.ShouldBe([Bundled, "serve"]);
        spec.WorkingDirectory.ShouldBe(@"C:\repo");
        spec.Source.ShouldBe(ServerSource.Bundled);
        spec.CommandLineArguments.ShouldBe("\"" + Bundled + "\" serve");
        spec.Environment["DOTNET_NOLOGO"].ShouldBe("1");
    }

    [Theory]
    [InlineData("a configured dll wins over the bundled one", ConfiguredDll, DefaultPath, null, new[] { Bundled, Dotnet, ConfiguredDll }, Dotnet, new[] { ConfiguredDll, "serve" }, ServerSource.Configured)]
    [InlineData("a configured executable in quotes runs directly", "\"" + ConfiguredExe + "\"", DefaultPath, null, new[] { ConfiguredExe }, ConfiguredExe, new[] { "serve" }, ServerSource.Configured)]
    [InlineData("a tool on PATH when nothing is bundled", null, @"C:\Windows;C:\Users\me\.dotnet\tools", null, new[] { Tool }, Tool, new[] { "serve" }, ServerSource.Path)]
    [InlineData("DOTNET_ROOT before PATH", null, DefaultPath, @"D:\dotnet", new[] { Bundled, Dotnet, @"D:\dotnet\dotnet.exe" }, @"D:\dotnet\dotnet.exe", new[] { Bundled, "serve" }, ServerSource.Bundled)]
    [InlineData("dotnet only in Program Files", null, @"C:\Windows", null, new[] { Bundled, Dotnet }, Dotnet, new[] { Bundled, "serve" }, ServerSource.Bundled)]
    public void Given_several_places_to_look_When_resolved_Then_the_first_in_order_is_used(
        string because, string? configured, string path, string? dotnetRoot, string[] existing, string fileName, string[] arguments, ServerSource source)
    {
        ServerLaunchSpec spec = ServerLocator.Resolve(Inputs(configured, path, dotnetRoot), Existing(existing)).Spec.ShouldNotBeNull(because);

        spec.FileName.ShouldBe(fileName);
        spec.Arguments.ShouldBe(arguments);
        spec.Source.ShouldBe(source);
    }

    [Theory]
    [InlineData(@"D:\missing\sagaro-rules.dll", DefaultPath, new[] { Bundled, Dotnet }, @"D:\missing\sagaro-rules.dll")] // no fallback to the bundled one
    [InlineData(null, DefaultPath, new string[0], "Server path")]
    [InlineData(null, @"C:\Windows", new[] { Bundled }, ".NET 10")]
    public void Given_the_server_or_dotnet_is_missing_When_resolved_Then_the_error_says_what_to_fix(
        string? configured, string path, string[] existing, string expectedInError)
    {
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(configured, path), Existing(existing));

        result.Spec.ShouldBeNull();
        result.Error.ShouldNotBeNull().ShouldContain(expectedInError);
    }

    [Fact]
    public void Given_PATH_with_quotes_blanks_and_bad_entries_Then_they_are_skipped()
    {
        string? found = ServerLocator.FindOnPath("dotnet.exe", "; \"C:\\Program Files\\dotnet\" ;C:\\bad|path", Existing(Dotnet));

        found.ShouldBe(Dotnet);
    }
}

public sealed class CommandLineTests
{
    [Theory]
    [InlineData("serve", "serve")]
    [InlineData(@"C:\Program Files\x\sagaro-rules.dll", "\"C:\\Program Files\\x\\sagaro-rules.dll\"")]
    [InlineData("", "\"\"")]
    [InlineData("a\"b", "\"a\\\"b\"")]
    [InlineData(@"C:\dir with space\", "\"C:\\dir with space\\\\\"")]
    [InlineData(@"a\\""b", "\"a\\\\\\\\\\\"b\"")]
    public void Given_an_argument_When_quoted_Then_CommandLineToArgvW_reads_it_back(string argument, string expected) =>
        CommandLine.Quote(argument).ShouldBe(expected);

    [Fact]
    public void Given_arguments_When_joined_Then_only_those_that_need_it_are_quoted() =>
        CommandLine.Join([@"C:\a b\s.dll", "serve"]).ShouldBe("\"C:\\a b\\s.dll\" serve");
}
