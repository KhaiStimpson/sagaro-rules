using Sagaro.Rules.Core.Examples;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

/// <summary>The sample rules' examples are tests, run against the sample project's own source.</summary>
public sealed class SampleRuleExampleTests
{
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    public static TheoryData<string> SampleRulesWithExamples() =>
        [.. new[]
        {
            "samples/.sagaro/rules/SR0002-no-datetime-now.yaml",
            "samples/Contoso.Orders/.sagaro/rules/SR0003-no-new-httpclient.yaml",
            "samples/Contoso.Orders.Api/.sagaro/rules/SR0011-throw-if-null.yaml",
        }];

    [Theory]
    [MemberData(nameof(SampleRulesWithExamples))]
    public void Given_a_sample_rule_When_its_examples_run_Then_they_pass(string relativePath)
    {
        Rule rule = RuleParser.Parse(RepoFiles.PathOf(relativePath), RepoFiles.Read(relativePath)).Rule!;
        string[] projectSource = [ImplicitUsings, .. Directory.GetFiles(RepoFiles.PathOf("samples/Contoso.Orders"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText)];

        RuleExampleResult result = RuleExampleRunner.Run(rule, TestReferences.Framework, projectSource, TestContext.Current.CancellationToken);

        result.Failures.ShouldBeEmpty();
        result.Passed.ShouldBeTrue();
    }

    [Fact]
    public void Given_the_sample_controller_rule_When_its_examples_run_against_asp_net_stand_ins_Then_they_pass()
    {
        const string RelativePath = "samples/Contoso.Orders.Api/.sagaro/rules/SR0010-controllers-need-auth.yaml";
        Rule rule = RuleParser.Parse(RepoFiles.PathOf(RelativePath), RepoFiles.Read(RelativePath)).Rule!;

        RuleExampleResult result = RuleExampleRunner.Run(rule, [.. TestReferences.Framework, TestAssemblies.AspNetCore], [], TestContext.Current.CancellationToken);

        result.Failures.ShouldBeEmpty();
        result.Passed.ShouldBeTrue();
    }
}
