using Sagaro.Rules.VisualStudio.Host.Server;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class ServerLocatorTests
{
    private const string Extension = @"C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\Extensions\sagaro";
    private const string Bundled = Extension + @"\server\sagaro-rules.dll";
    private const string Dotnet = @"C:\Program Files\dotnet\dotnet.exe";

    private static ServerLocatorInputs Inputs(string? configured = null, string? path = @"C:\Windows;C:\Program Files\dotnet", string? dotnetRoot = null) => new()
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

    [Fact]
    public void Given_a_configured_dll_Then_it_wins_over_the_bundled_one()
    {
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(configured: @"D:\dev\sagaro-rules.dll"), Existing(Bundled, Dotnet, @"D:\dev\sagaro-rules.dll"));

        result.Spec!.Arguments.ShouldBe([@"D:\dev\sagaro-rules.dll", "serve"]);
        result.Spec.Source.ShouldBe(ServerSource.Configured);
    }

    [Fact]
    public void Given_a_configured_executable_in_quotes_Then_it_runs_directly()
    {
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(configured: "\"D:\\tools\\sagaro-rules.exe\""), Existing(@"D:\tools\sagaro-rules.exe"));

        result.Spec!.FileName.ShouldBe(@"D:\tools\sagaro-rules.exe");
        result.Spec.Arguments.ShouldBe(["serve"]);
    }

    [Fact]
    public void Given_a_configured_path_that_does_not_exist_Then_the_error_names_it()
    {
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(configured: @"D:\missing\sagaro-rules.dll"), Existing(Bundled, Dotnet));

        result.Spec.ShouldBeNull();
        result.Error.ShouldNotBeNull().ShouldContain(@"D:\missing\sagaro-rules.dll");
    }

    [Fact]
    public void Given_no_bundled_server_Then_a_tool_on_PATH_is_used()
    {
        const string tool = @"C:\Users\me\.dotnet\tools\sagaro-rules.exe";
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(path: @"C:\Windows;C:\Users\me\.dotnet\tools"), Existing(tool));

        result.Spec!.FileName.ShouldBe(tool);
        result.Spec.Source.ShouldBe(ServerSource.Path);
    }

    [Fact]
    public void Given_nothing_Then_the_error_says_what_to_do()
    {
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(), Existing());

        result.Spec.ShouldBeNull();
        result.Error.ShouldNotBeNull().ShouldContain("Server path");
    }

    [Fact]
    public void Given_the_bundled_server_but_no_dotnet_Then_the_error_asks_for_the_runtime()
    {
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(path: @"C:\Windows"), Existing(Bundled));

        result.Error.ShouldNotBeNull().ShouldContain(".NET 10");
    }

    [Fact]
    public void Given_DOTNET_ROOT_Then_its_dotnet_is_preferred()
    {
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(dotnetRoot: @"D:\dotnet"), Existing(Bundled, Dotnet, @"D:\dotnet\dotnet.exe"));

        result.Spec!.FileName.ShouldBe(@"D:\dotnet\dotnet.exe");
    }

    [Fact]
    public void Given_dotnet_only_in_Program_Files_Then_it_is_found()
    {
        ServerLaunchResult result = ServerLocator.Resolve(Inputs(path: @"C:\Windows"), Existing(Bundled, Dotnet));

        result.Spec!.FileName.ShouldBe(Dotnet);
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
    public void Quote_round_trips_through_CommandLineToArgvW_rules(string argument, string expected) =>
        CommandLine.Quote(argument).ShouldBe(expected);

    [Fact]
    public void Join_quotes_only_what_needs_it() =>
        CommandLine.Join([@"C:\a b\s.dll", "serve"]).ShouldBe("\"C:\\a b\\s.dll\" serve");
}
