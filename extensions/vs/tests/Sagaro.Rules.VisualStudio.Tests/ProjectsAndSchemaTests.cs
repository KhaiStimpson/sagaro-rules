using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Projects;
using Sagaro.Rules.VisualStudio.Host.Schema;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class AutoStartPolicyTests
{
    [Theory]
    [InlineData("the repo layer, above the solution", AutoStartMode.WhenRulesFolderExists, @"C:\repo\src", new[] { @"C:\repo\.git", @"C:\repo\.sagaro", @"C:\repo\src" }, true)]
    [InlineData("a project layer, below the solution", AutoStartMode.WhenRulesFolderExists, @"C:\repo", new[] { @"C:\repo\.git", @"C:\repo\src", @"C:\repo\src\Shop.Web", @"C:\repo\src\Shop.Web\.sagaro" }, true)]
    [InlineData("outside the repo", AutoStartMode.WhenRulesFolderExists, @"C:\repo\src", new[] { @"C:\.sagaro", @"C:\repo\.git", @"C:\repo\src" }, false)]
    [InlineData("only in bin", AutoStartMode.WhenRulesFolderExists, @"C:\repo", new[] { @"C:\repo\.git", @"C:\repo\bin", @"C:\repo\bin\.sagaro" }, false)]
    [InlineData("too deep", AutoStartMode.WhenRulesFolderExists, @"C:\repo", new[] { @"C:\repo\.git", @"C:\repo\a", @"C:\repo\a\b", @"C:\repo\a\b\c", @"C:\repo\a\b\c\.sagaro" }, false)]
    [InlineData("nowhere, but always start", AutoStartMode.Always, @"C:\x", new string[0], true)]
    [InlineData("in the solution, but start on demand", AutoStartMode.OnDemand, @"C:\x", new[] { @"C:\x\.sagaro" }, false)]
    public void Given_a_sagaro_folder_When_the_solution_opens_Then_the_mode_decides_whether_it_starts(
        string sagaroFolder, AutoStartMode mode, string solutionDirectory, string[] directories, bool expected) =>
        AutoStartPolicy.ShouldStart(mode, solutionDirectory, new FakeTree(directories)).ShouldBe(expected, sagaroFolder);

    [Theory]
    [InlineData("below the home folder", @"loose\App")]
    [InlineData("the home folder itself", "")]
    public void Given_only_the_user_store_When_a_solution_outside_git_opens_Then_it_does_not_count_as_the_repos_rules(string solutionFolder, string relative)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string solution = Path.Combine(home, relative);
        FakeTree tree = new(Path.Combine(home, ".sagaro"), solution);

        AutoStartPolicy.ShouldStart(AutoStartMode.WhenRulesFolderExists, solution, tree).ShouldBeFalse(solutionFolder);
        AutoStartPolicy.FindRulesFolderAbove(solution, tree).ShouldBeNull(solutionFolder);
    }

    [Fact]
    public void Given_a_repo_layer_folder_above_the_solution_When_looked_for_Then_its_path_is_found() =>
        AutoStartPolicy.FindRulesFolderAbove(@"C:\repo\src", new FakeTree(@"C:\repo\.git", @"C:\repo\.sagaro", @"C:\repo\src")).ShouldBe(@"C:\repo\.sagaro");

    [Theory]
    [InlineData("a .slnx with rules", @"C:\repo\Bookings\Bookings.slnx", null, AutoStartMode.WhenRulesFolderExists, SolutionStartAction.Start)]
    [InlineData("an open folder with rules", @"C:\repo\Bookings", null, AutoStartMode.WhenRulesFolderExists, SolutionStartAction.Start)]
    [InlineData("already running", @"C:\repo\Bookings\Bookings.slnx", @"c:\REPO\Bookings\Bookings.slnx", AutoStartMode.Always, SolutionStartAction.AlreadyRunning)]
    [InlineData("another one running", @"C:\repo\Bookings\Bookings.slnx", @"C:\other\Other.sln", AutoStartMode.WhenRulesFolderExists, SolutionStartAction.Start)]
    [InlineData("no rules", @"C:\elsewhere\App.sln", null, AutoStartMode.WhenRulesFolderExists, SolutionStartAction.SkippedByPolicy)]
    [InlineData("nothing open", null, null, AutoStartMode.Always, SolutionStartAction.NoWorkspace)]
    public void Given_a_workspace_When_it_has_loaded_Then_the_start_action_is_decided(
        string workspaceKind, string? workspace, string? running, AutoStartMode mode, SolutionStartAction expected)
    {
        FakeTree tree = new(@"C:\repo\.git", @"C:\repo\Bookings", @"C:\repo\Bookings\.sagaro", @"C:\elsewhere");

        AutoStartPolicy.Decide(workspace, running, mode, tree).ShouldBe(expected, workspaceKind);
    }

    private sealed class FakeTree(params string[] directories) : IDirectoryProbe
    {
        public bool DirectoryExists(string path) => directories.Contains(path, StringComparer.OrdinalIgnoreCase);

        public bool PathExists(string path) => DirectoryExists(path);

        public IEnumerable<string> GetDirectories(string path) =>
            directories.Where(d => string.Equals(Path.GetDirectoryName(d), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class WorkspaceFolderTests
{
    [Fact]
    public void Given_a_solution_file_When_its_folder_is_read_Then_it_is_the_one_holding_it() =>
        WorkspaceFolder.Of(@"C:\nowhere-sagaro\Shop.sln").ShouldBe(@"C:\nowhere-sagaro");
}

public sealed class SolutionStateTests
{
    [Fact]
    public void Given_projects_and_a_draft_When_the_solution_is_forgotten_Then_neither_is_left_for_the_next_one()
    {
        SolutionState solution = new()
        {
            Projects = [new ProjectInfo("Shop.Web", @"C:\repo\Shop.Web\Shop.Web.csproj")],
            Persisted = new JObject { ["draft"] = "half-written" },
        };

        solution.Forget();

        solution.Projects.ShouldBeNull();
        solution.Persisted.ShouldBeNull();
    }
}

public sealed class SchemaModelineTests
{
    [Theory]
    [InlineData("id: SR0003\r\ntitle: x\r\n", "\r\n")]
    [InlineData("# Ban DateTime.Now\nid: SR0001\n", "\n")] // an ordinary comment is not a modeline
    public void Given_a_file_without_a_modeline_When_added_Then_it_comes_first_and_line_endings_are_kept(string text, string newline)
    {
        SchemaModeline.HasModeline(text).ShouldBeFalse();
        SchemaModeline.Add(text).ShouldBe(SchemaModeline.Line + newline + text);
        SchemaModeline.Line.ShouldStartWith("# yaml-language-server: $schema=https://");
        SchemaModeline.Line.ShouldEndWith("/schema/sagaro-rule.schema.json");
    }

    [Theory]
    [InlineData("# yaml-language-server: $schema=../../schema/sagaro-rule.schema.json\nid: SR0001\n")]
    [InlineData("#yaml-language-server: $schema=x\nid: SR0001\n")]
    [InlineData("id: SR0001\n# yaml-language-server: $schema=x\n")]
    public void Given_a_file_with_a_modeline_When_added_Then_it_is_left_alone(string text)
    {
        SchemaModeline.HasModeline(text).ShouldBeTrue();
        SchemaModeline.Add(text).ShouldBe(text);
    }

    [Fact]
    public void Given_rules_in_repo_project_and_bin_folders_When_searched_Then_bin_and_other_files_are_skipped()
    {
        string root = Path.Combine(Path.GetTempPath(), "sagaro-vs-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            Write(root, @".sagaro\rules\SR0001-a.yaml");
            Write(root, @"src\Shop\.sagaro\rules\SR0002-b.yml");
            Write(root, @"src\Shop\bin\Debug\.sagaro\rules\SR0003-c.yaml");
            Write(root, @".sagaro\rules\notes.txt");

            IReadOnlyList<string> files = SchemaModeline.FindRuleFiles(root);

            files.Select(f => Path.GetFileName(f)).OrderBy(f => f, StringComparer.Ordinal).ShouldBe(["SR0001-a.yaml", "SR0002-b.yml"]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Write(string root, string relative)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "id: SR0001\n");
    }
}
