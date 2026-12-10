using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>
/// Rules in the root's, <c>src</c>'s and <c>src/App</c>'s <c>.sagaro/rules/</c> with one id: the deepest folder wins, as it
/// always has, and the CLI (explicit layers) and the analyzer (layers from the paths) pick the same rule.
/// </summary>
public sealed class NestedRuleFoldersTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sagaro-nested-" + Guid.NewGuid().ToString("N")[..8]);

    public NestedRuleFoldersTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, ".git"));
    }

    [Fact]
    public void Given_rules_with_one_id_in_three_nested_folders_When_the_cli_and_the_analyzer_load_them_Then_both_run_the_deepest_one()
    {
        string rootRule = WriteRule(".", "root");
        string srcRule = WriteRule("src", "src");
        string appRule = WriteRule(Path.Combine("src", "App"), "app");
        string csproj = Path.Combine(_root, "src", "App", "App.csproj");
        File.WriteAllText(csproj, "<Project Sdk=\"Microsoft.NET.Sdk\" />");

        using AdhocWorkspace workspace = new();
        ProjectId id = ProjectId.CreateNewId();
        Project project = workspace.AddProject(ProjectInfo.Create(id, VersionStamp.Create(), "App", "App", LanguageNames.CSharp, filePath: csproj)
            .WithAdditionalDocuments([.. new[] { rootRule, srcRule, appRule }.Select(p => DocumentInfo.Create(DocumentId.CreateNewId(id), Path.GetFileName(p), filePath: p, loader: TextLoader.From(TextAndVersion.Create(SourceText.From(File.ReadAllText(p)), VersionStamp.Create()))))]));

        RuleLoadResult cli = RuleLoader.Load(ProjectRules.FilesFor(project));
        RuleLoadResult analyzer = RuleLoader.Load([.. new[] { rootRule, srcRule, appRule }.Select(p => new RuleFile(p, File.ReadAllText(p)))]);

        cli.Errors.Where(e => !e.IsWarning).ShouldBeEmpty();
        analyzer.Errors.Where(e => !e.IsWarning).ShouldBeEmpty();
        cli.Rules.ShouldHaveSingleItem().Message.ShouldBe("app");
        analyzer.Rules.ShouldHaveSingleItem().Message.ShouldBe("app");
    }

    [Fact]
    public void Given_two_rules_with_one_id_in_one_folder_When_loaded_Then_neither_runs()
    {
        string first = WriteRule("src", "first");
        string second = Path.Combine(Path.GetDirectoryName(first)!, "SR0001-other.yaml");
        File.WriteAllText(second, File.ReadAllText(first).Replace("first", "second", StringComparison.Ordinal));
        WriteRule(".", "root");

        RuleLoadResult loaded = RuleLoader.Load(ProjectRules.Read([_root, Path.Combine(_root, "src")]));

        loaded.Rules.ShouldBeEmpty();
        loaded.Errors.Count(e => e.Message.Contains("claimed by 2", StringComparison.Ordinal)).ShouldBe(2);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string WriteRule(string folder, string message)
    {
        string rules = Path.Combine(_root, folder, ".sagaro", "rules");
        Directory.CreateDirectory(rules);
        string path = Path.Combine(rules, "SR0001-rule.yaml");
        File.WriteAllText(path, $"id: SR0001\ntitle: \"Rule\"\nseverity: warning\nmessage: \"{message}\"\nmatch: \"System.Console.WriteLine($x$)\"\n");
        return Path.GetFullPath(path);
    }
}
