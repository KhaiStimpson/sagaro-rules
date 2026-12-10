using Sagaro.Rules.VisualStudio.Host.Projects;
using Sagaro.Rules.VisualStudio.Host.Schema;

namespace Sagaro.Rules.VisualStudio.Tests;

public sealed class AutoStartPolicyTests
{
    [Fact]
    public void Given_a_repo_layer_folder_above_the_solution_Then_it_starts()
    {
        FakeTree tree = new(@"C:\repo\.git", @"C:\repo\.sagaro", @"C:\repo\src");

        AutoStartPolicy.ShouldStart(AutoStartMode.WhenRulesFolderExists, @"C:\repo\src", tree).ShouldBeTrue();
        AutoStartPolicy.FindRulesFolderAbove(@"C:\repo\src", tree).ShouldBe(@"C:\repo\.sagaro");
    }

    [Fact]
    public void Given_a_project_layer_folder_below_the_solution_Then_it_starts()
    {
        FakeTree tree = new(@"C:\repo\.git", @"C:\repo\src", @"C:\repo\src\Shop.Web", @"C:\repo\src\Shop.Web\.sagaro");

        AutoStartPolicy.ShouldStart(AutoStartMode.WhenRulesFolderExists, @"C:\repo", tree).ShouldBeTrue();
    }

    [Fact]
    public void Given_a_sagaro_folder_outside_the_repo_Then_it_does_not_count()
    {
        FakeTree tree = new(@"C:\.sagaro", @"C:\repo\.git", @"C:\repo\src");

        AutoStartPolicy.ShouldStart(AutoStartMode.WhenRulesFolderExists, @"C:\repo\src", tree).ShouldBeFalse();
    }

    [Fact]
    public void Given_rules_only_in_bin_or_too_deep_Then_it_does_not_start()
    {
        FakeTree tree = new(@"C:\repo\.git", @"C:\repo\bin", @"C:\repo\bin\.sagaro", @"C:\repo\a", @"C:\repo\a\b", @"C:\repo\a\b\c", @"C:\repo\a\b\c\.sagaro");

        AutoStartPolicy.ShouldStart(AutoStartMode.WhenRulesFolderExists, @"C:\repo", tree).ShouldBeFalse();
    }

    [Fact]
    public void Always_and_OnDemand_ignore_the_folders()
    {
        FakeTree empty = new();

        AutoStartPolicy.ShouldStart(AutoStartMode.Always, @"C:\x", empty).ShouldBeTrue();
        AutoStartPolicy.ShouldStart(AutoStartMode.OnDemand, @"C:\x", new FakeTree(@"C:\x\.sagaro")).ShouldBeFalse();
    }

    private sealed class FakeTree(params string[] directories) : IDirectoryProbe
    {
        public bool DirectoryExists(string path) => directories.Contains(path, StringComparer.OrdinalIgnoreCase);

        public bool PathExists(string path) => DirectoryExists(path);

        public IEnumerable<string> GetDirectories(string path) =>
            directories.Where(d => string.Equals(Path.GetDirectoryName(d), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class SchemaModelineTests
{
    [Fact]
    public void Add_puts_the_modeline_first_and_keeps_line_endings()
    {
        string updated = SchemaModeline.Add("id: SR0003\r\ntitle: x\r\n");

        updated.ShouldBe(SchemaModeline.Line + "\r\nid: SR0003\r\ntitle: x\r\n");
        SchemaModeline.Line.ShouldStartWith("# yaml-language-server: $schema=https://");
        SchemaModeline.Line.ShouldEndWith("/schema/sagaro-rule.schema.json");
    }

    [Theory]
    [InlineData("# yaml-language-server: $schema=../../schema/sagaro-rule.schema.json\nid: SR0001\n")]
    [InlineData("#yaml-language-server: $schema=x\nid: SR0001\n")]
    [InlineData("id: SR0001\n# yaml-language-server: $schema=x\n")]
    public void Add_leaves_files_that_already_have_a_modeline(string text)
    {
        SchemaModeline.HasModeline(text).ShouldBeTrue();
        SchemaModeline.Add(text).ShouldBe(text);
    }

    [Fact]
    public void An_ordinary_comment_is_not_a_modeline() =>
        SchemaModeline.HasModeline("# Ban DateTime.Now\nid: SR0001\n").ShouldBeFalse();

    [Fact]
    public void FindRuleFiles_finds_repo_and_project_layers_and_skips_bin()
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
