using Sagaro.Rules.Core.Docs;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests.Docs;

/// <summary>
/// docs/rules/examples/ holds the generated pages for the sample rules. This keeps them in step with the renderer;
/// set SAGARO_UPDATE_DOCS=1 and run the tests to regenerate them.
/// </summary>
public sealed class RuleDocsExamplesTests
{
    private const string ExamplesFolder = "docs/rules/examples/";

    public static TheoryData<string> SampleRules() =>
    [
        "samples/.sagaro/rules/SR0002-no-datetime-now.yaml",
        "samples/Contoso.Orders/.sagaro/rules/SR0003-no-new-httpclient.yaml",
        "samples/PackageConsumer/.sagaro/rules/SR0101-no-console-writeline.yaml",
    ];

    [Theory]
    [MemberData(nameof(SampleRules))]
    public void Given_a_sample_rule_When_its_page_is_rendered_Then_docs_rules_examples_has_it(string relativePath)
    {
        Rule rule = RuleParser.Parse(RepoFiles.PathOf(relativePath), RepoFiles.Read(relativePath)).Rule.ShouldNotBeNull();
        string page = RuleDocsRenderer.Render(rule, RepoFiles.Root);
        string target = ExamplesFolder + RuleDocsRenderer.PageName(rule);

        if (Environment.GetEnvironmentVariable("SAGARO_UPDATE_DOCS") == "1")
        {
            Directory.CreateDirectory(RepoFiles.PathOf(ExamplesFolder));
            File.WriteAllText(RepoFiles.PathOf(target), page);
        }

        File.Exists(RepoFiles.PathOf(target)).ShouldBeTrue($"{target} is missing; run the tests with SAGARO_UPDATE_DOCS=1");
        RepoFiles.Read(target).Replace("\r\n", "\n").ShouldBe(page, $"{target} is out of date; run the tests with SAGARO_UPDATE_DOCS=1");
    }
}
