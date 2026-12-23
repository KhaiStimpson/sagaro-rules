using System.Text.Json.Nodes;
using Json.Schema;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Tests;

/// <summary>The schema (editor autocomplete) and the parser (the engine) must agree on what a valid rule file is.</summary>
public sealed class RuleSchemaTests
{
    private static readonly JsonSchema Schema = JsonSchema.FromText(File.ReadAllText(RepoFiles.PathOf("schema/sagaro-rule.schema.json")));

    public static TheoryData<string> SampleRuleFiles() =>
        [.. new[] { "samples", "packs" }.SelectMany(f => Directory.GetFiles(RepoFiles.PathOf(f), "*.yaml", SearchOption.AllDirectories))
            .Where(p => RuleLoader.IsRuleFile(p) || IsPackRule(p))
            .Select(p => Path.GetRelativePath(RepoFiles.Root, p))];

    public static TheoryData<int> SchemaExamples() =>
        [.. Enumerable.Range(0, JsonNode.Parse(File.ReadAllText(RepoFiles.PathOf("schema/sagaro-rule.schema.json")))!["examples"]!.AsArray().Count)];

    public static TheoryData<string, string> InvalidRules() => new()
    {
        { "no id", "match: System.DateTime.Now\n" },
        { "id below the pool", "id: SR0000\nmatch: System.DateTime.Now\n" },
        { "id above the pool", "id: SR9001\nmatch: System.DateTime.Now\n" },
        { "reserved id", "id: SR9999\nmatch: System.DateTime.Now\n" },
        { "unknown severity", "id: SR0001\nseverity: loud\nmatch: System.DateTime.Now\n" },
        { "capitalised severity", "id: SR0001\nseverity: Error\nmatch: System.DateTime.Now\n" },
        { "enabled not a boolean", "id: SR0001\nenabled: maybe\nmatch: System.DateTime.Now\n" },
        { "nothing to check", "id: SR0001\ntitle: Nothing\n" },
        { "switching on with another key", "id: SR5001\nenabled: true\nseverity: error\n" },
        { "match and forbid", "id: SR0001\nmatch: System.DateTime.Now\nforbid:\n  namespaces: [System.Data]\n" },
        { "match and require", "id: SR0001\nmatch: System.DateTime.Now\nrequire:\n  on: class\n  anyAttribute: [System.SerializableAttribute]\n" },
        { "require on a struct", "id: SR0001\nrequire:\n  on: struct\n  anyAttribute: [System.SerializableAttribute]\n" },
        { "require without anyAttribute", "id: SR0001\nrequire:\n  on: class\n" },
        { "forbid without namespaces", "id: SR0001\nforbid:\n  namespaces: []\n" },
        { "absolute glob", "id: SR0001\nmatch: System.DateTime.Now\nscope:\n  include: [\"/src/**\"]\n" },
        { "brace glob", "id: SR0001\nmatch: System.DateTime.Now\nscope:\n  exclude: [\"{a,b}/**\"]\n" },
        { "glob going up", "id: SR0001\nmatch: System.DateTime.Now\nscope:\n  include: [\"../x/**\"]\n" },
        { "examples not a section", "id: SR0001\nmatch: System.DateTime.Now\nexamples: nope\n" },
        { "title is a list", "id: SR0001\nmatch: System.DateTime.Now\ntitle:\n  - a\n" },
        { "empty match", "id: SR0001\nmatch: \"\"\n" },
        { "empty match list", "id: SR0001\nmatch: []\n" },
    };

    [Theory]
    [MemberData(nameof(SampleRuleFiles))]
    public void Given_a_sample_rule_file_When_checked_Then_the_schema_and_the_parser_both_accept_it(string relativePath)
    {
        string yaml = File.ReadAllText(RepoFiles.PathOf(relativePath));

        EvaluationResults schema = Validate(yaml);

        schema.IsValid.ShouldBeTrue(Describe(schema));
        string path = RepoFiles.PathOf(relativePath);
        List<RuleFile> files = [IsPackRule(path) ? new RuleFile(path, yaml, RuleLayer.Pack, pack: "Contoso.Rules") : new RuleFile(path, yaml)];
        if (!IsPackRule(path) && Path.GetFileName(path)[..6] is var id && RuleIds.IsInPackPool(id))
        {
            files.Add(A.Rule().WithId(id).InPack().ToRuleFile()); // an override is only valid with the pack it overrides
        }

        CompiledRuleSet.Create(files).Errors.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(SchemaExamples))]
    public void Given_an_example_in_the_schema_When_validated_Then_it_is_valid(int index)
    {
        JsonNode example = JsonNode.Parse(File.ReadAllText(RepoFiles.PathOf("schema/sagaro-rule.schema.json")))!["examples"]![index]!;

        EvaluationResults result = Schema.Evaluate(example, new EvaluationOptions { OutputFormat = OutputFormat.List });

        result.IsValid.ShouldBeTrue(Describe(result));
    }

    [Theory]
    [MemberData(nameof(InvalidRules))]
    public void Given_an_invalid_rule_When_checked_Then_the_schema_and_the_parser_both_reject_it(string why, string yaml)
    {
        EvaluationResults schema = Validate(yaml);
        CompiledRuleSet rules = CompiledRuleSet.Create([new RuleFile(TestPaths.RepoRules + "SR0001-rule.yaml", yaml)]);

        schema.IsValid.ShouldBeFalse($"schema accepted: {why}");
        rules.Errors.ShouldContain(e => !e.IsWarning, $"parser accepted: {why}");
    }

    [Fact]
    public void Given_the_spec_example_with_every_field_When_checked_Then_the_schema_and_the_parser_both_accept_it()
    {
        RuleBuilder rule = A.Rule()
            .WithTitle("Use IsBlank()")
            .WithSeverity("info")
            .WithMessage("Use $value$.IsBlank()")
            .WithHelpUrl("https://wiki.contoso.com/SR0001")
            .Matching("string.IsNullOrWhiteSpace($value:string$)")
            .ReplacingWith("$value$.IsBlank()")
            .WithUsing("Contoso.Extensions")
            .WithExamples("if (string.IsNullOrWhiteSpace(name)) return;", "if (name.IsBlank()) return;")
            .Including("src/**")
            .Excluding("**/Generated/**")
            .InProjects("Contoso.*");

        EvaluationResults schema = Validate(rule.ToYaml());

        schema.IsValid.ShouldBeTrue(Describe(schema));
        CompiledRuleSet.Create([rule.ToRuleFile()]).Errors.ShouldBeEmpty();
    }

    private static bool IsPackRule(string path) => path.Replace('\\', '/').Contains("/sagaro/rules/", StringComparison.Ordinal);

    private static EvaluationResults Validate(string yaml) =>
        Schema.Evaluate(YamlJson.ToJson(yaml), new EvaluationOptions { OutputFormat = OutputFormat.List });

    private static string Describe(EvaluationResults results) =>
        string.Join("; ", (results.Details ?? []).Where(d => d.Errors is not null).SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}")));
}
