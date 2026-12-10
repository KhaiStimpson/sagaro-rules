using System.Text.Json.Nodes;
using Json.Schema;
using Sagaro.Rules.Core.Store;
using YamlDotNet.RepresentationModel;

namespace Sagaro.Rules.Core.Tests.Store;

/// <summary>The store's schemas (editor completion for ~/.sagaro/config.yaml and repos.yaml) agree with the code that reads the files.</summary>
public sealed class StoreSchemaTests
{
    private static readonly JsonSchema ConfigSchema = JsonSchema.FromText(File.ReadAllText(RepoFiles.PathOf("schema/sagaro-store-config.schema.json")));
    private static readonly JsonSchema ReposSchema = JsonSchema.FromText(File.ReadAllText(RepoFiles.PathOf("schema/sagaro-repos.schema.json")));

    [Fact]
    public void Given_every_known_setting_When_compared_with_the_schema_Then_keys_and_values_match()
    {
        JsonNode properties = JsonNode.Parse(File.ReadAllText(RepoFiles.PathOf("schema/sagaro-store-config.schema.json")))!["properties"]!;
        foreach (StoreSettings.Setting setting in StoreSettings.Known)
        {
            JsonNode? node = properties[setting.Section]?["properties"]?[setting.Name];
            node.ShouldNotBeNull(setting.Key);
            if (node["enum"] is JsonArray values)
            {
                values.Where(v => v!.GetValueKind() == System.Text.Json.JsonValueKind.String).Select(v => v!.GetValue<string>()).ShouldBe(setting.Values, setting.Key);
            }
        }
    }

    [Fact]
    public void Given_every_setting_set_and_rendered_When_validated_Then_the_schema_accepts_it()
    {
        StoreSettings settings = StoreSettings.Defaults;
        foreach (StoreSettings.Setting setting in StoreSettings.Known)
        {
            settings = settings.With(setting.Key, setting.Values[^1]).Settings!;
        }

        Validate(ConfigSchema, settings.Render()).ShouldBeTrue();
    }

    [Theory]
    [InlineData("claude:\n  prePr: sometimes\n")]
    [InlineData("claude:\n  colour: blue\n")]
    [InlineData("team:\n  x: 1\n")]
    public void Given_a_bad_config_When_validated_Then_the_schema_rejects_it_and_the_reader_reports_it(string yaml)
    {
        Validate(ConfigSchema, yaml).ShouldBeFalse();
        StoreSettings.Parse(yaml).Problems.ShouldNotBeEmpty();
    }

    [Fact]
    public void Given_an_index_the_tools_wrote_When_validated_Then_the_schema_accepts_it()
    {
        RepoIndex index = RepoIndex.Parse(null);
        index.Record("github.com/contoso/shop", @"C:\src\shop");
        index.Record("local/0123456789abcdef", "/home/me/scratch");

        Validate(ReposSchema, index.Render()).ShouldBeTrue();
    }

    [Fact]
    public void Given_an_index_with_a_bad_key_When_validated_Then_the_schema_rejects_it() =>
        Validate(ReposSchema, "\"../etc\":\n  paths: [x]\n").ShouldBeFalse();

    private static bool Validate(JsonSchema schema, string yaml)
    {
        YamlStream stream = [];
        stream.Load(new StringReader(yaml));
        JsonNode? json = ToJson(stream.Documents[0].RootNode);
        return schema.Evaluate(json).IsValid;
    }

    private static JsonNode? ToJson(YamlNode node) => node switch
    {
        YamlMappingNode map => new JsonObject(map.Children.Select(c => KeyValuePair.Create(((YamlScalarNode)c.Key).Value!, ToJson(c.Value)))),
        YamlSequenceNode list => new JsonArray([.. list.Children.Select(ToJson)]),
        YamlScalarNode { Value: "true" or "false" } scalar when scalar.Style == YamlDotNet.Core.ScalarStyle.Plain => JsonValue.Create(scalar.Value == "true"),
        YamlScalarNode scalar => JsonValue.Create(scalar.Value),
        _ => null,
    };
}
