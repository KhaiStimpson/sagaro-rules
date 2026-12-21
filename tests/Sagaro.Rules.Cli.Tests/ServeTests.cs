using Newtonsoft.Json.Linq;
using Sagaro.Rules.Cli.Serve;
using Sagaro.Rules.Cli.Tests.Infrastructure;
using StreamJsonRpc;

namespace Sagaro.Rules.Cli.Tests;

[Trait("Category", "Integration")]
public sealed class ServeTests
{
    private const string Client = "src/Shop.Web/OrderClient.cs";
    private const string Validator = "src/Shop.Core/Customers/CustomerValidator.cs";

    private static async Task<ServeClient> StartAsync(FixtureRepo repo)
    {
        ServeClient serve = ServeClient.Start();
        JToken initialized = await serve.RequestAsync("initialize", new { workspace = repo.Root, clientName = "cli", protocolVersion = 1, watchFiles = false, warmUp = false });
        initialized["protocolVersion"]!.Value<int>().ShouldBe(1);
        JToken loaded = serve.Next("sagaro/workspaceLoaded");
        loaded["error"].ShouldBeNull(serve.Log);
        loaded["projectCount"]!.Value<int>().ShouldBe(2);
        return serve;
    }

    [Fact]
    public async Task Given_a_client_When_it_drives_the_whole_protocol_Then_each_step_answers_as_documented()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);

        JToken preview = await serve.RequestAsync("previewMatches", new { pattern = "System.DateTime.Now" });
        preview["totalMatches"]!.Value<int>().ShouldBe(2);
        preview["fileCount"]!.Value<int>().ShouldBe(2);
        preview["matches"]![0]!["range"]!["start"]!["line"]!.Value<int>().ShouldBeGreaterThan(0);

        await serve.Rpc.NotifyWithParameterObjectAsync("sagaro/didChange", new { path = repo.PathOf(Client), text = repo.Read(Client).Replace("return \"unknown\";", "return \"unknown \" + DateTime.Now;", StringComparison.Ordinal) });
        serve.Next("sagaro/solutionChanged")["reason"]!.Value<string>().ShouldBe("didChange");
        JToken afterEdit = await serve.RequestAsync("previewMatches", new { pattern = "System.DateTime.Now" });
        afterEdit["totalMatches"]!.Value<int>().ShouldBe(3);

        JToken inferred = await serve.RequestAsync("inferRule", new { before = "string.IsNullOrWhiteSpace(customer.Name)", after = "customer.Name.IsBlank()" });
        inferred["draft"]!["match"]!.Value<string>().ShouldBe("string.IsNullOrWhiteSpace($name$)");
        inferred["placeholders"]![0]!["text"]!.Value<string>().ShouldBe("customer.Name");

        JToken created = await serve.RequestAsync("createRule", new { draft = new { title = "No Console.WriteLine", match = "System.Console.WriteLine($x$)" }, layer = "project", projectPath = repo.PathOf("src/Shop.Web/Shop.Web.csproj") });
        created["id"]!.Value<string>().ShouldBe("SR0004");
        created["projectsToReload"]!.Values<string>().ShouldBe([repo.PathOf("src/Shop.Web/Shop.Web.csproj")]);
        File.Exists(created["path"]!.Value<string>()).ShouldBeTrue();

        JToken rules = await serve.RequestAsync("listRules", new { });
        rules["rules"]!.Select(r => r["id"]!.Value<string>()).ShouldBe(["SR0001", "SR0002", "SR0003", "SR0004"]);

        JToken? shutdown = await serve.RequestAsync("shutdown", new { });
        (shutdown is null || shutdown.Type == JTokenType.Null).ShouldBeTrue();
        await serve.Rpc.NotifyAsync("exit");
        (await serve.Server.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).ShouldBe(ExitCodes.Ok);
    }

    [Fact]
    public async Task Given_a_repo_rule_draft_When_creating_it_Then_every_project_it_reaches_is_to_be_reloaded()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);

        JToken created = await serve.RequestAsync("createRule", new { draft = new { title = "No Console.WriteLine", match = "System.Console.WriteLine($x$)" }, layer = "repo", projectPath = (string?)null });

        created["projectsToReload"]!.Values<string>().ShouldBe([repo.PathOf("src/Shop.Core/Shop.Core.csproj"), repo.PathOf("src/Shop.Web/Shop.Web.csproj")]);
        serve.Next("sagaro/rulesChanged")["paths"]![0]!.Value<string>().ShouldBe(created["path"]!.Value<string>());
    }

    [Fact]
    public async Task Given_a_draft_with_an_existing_id_When_creating_it_Then_that_rule_file_is_overwritten()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);

        JToken created = await serve.RequestAsync("createRule", new { draft = new { id = "SR0002", title = "Don't use DateTime.Now", severity = "error", match = "System.DateTime.Now" }, layer = "repo", projectPath = (string?)null });

        created["path"]!.Value<string>().ShouldBe(repo.PathOf(".sagaro/rules/SR0002-no-datetime-now.yaml"));
        repo.Read(".sagaro/rules/SR0002-no-datetime-now.yaml").ShouldContain("severity: error");
    }

    [Fact]
    public async Task Given_an_invalid_draft_When_creating_it_Then_the_error_names_the_field()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);

        RemoteInvocationException error = await Should.ThrowAsync<RemoteInvocationException>(() =>
            serve.RequestAsync("createRule", new { draft = new { title = "Broken", match = "string.IsNullOrWhiteSpace($value$)", replace = "$other$.IsBlank()" }, layer = "repo", projectPath = (string?)null }));

        error.ErrorCode.ShouldBe(SagaroServer.InvalidDraftCode);
        error.Message.ShouldStartWith("'replace' uses $other$, but 'match' doesn't bind it");
        JToken data = (JToken)error.ErrorData!;
        data["errors"]![0]!["field"]!.Value<string>().ShouldBe("replace");
    }

    [Fact]
    public async Task Given_a_rule_draft_with_a_scope_When_previewing_Then_the_scope_applies()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);

        JToken preview = await serve.RequestAsync("previewMatches", new { rule = new { match = "System.DateTime.Now", scope = new { projects = new[] { "Shop.Web" } } } });

        preview["totalMatches"]!.Value<int>().ShouldBe(1);
        preview["matches"]![0]!["project"]!.Value<string>().ShouldBe("Shop.Web");
    }

    [Fact]
    public async Task Given_a_selection_on_a_wrapped_call_When_generalizing_Then_a_ban_rule_and_a_replace_rule_are_offered()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);
        string[] lines = repo.Read(Validator).Split('\n');
        int line = Array.FindIndex(lines, l => l.Contains("string.IsNullOrWhiteSpace", StringComparison.Ordinal));
        int character = lines[line].IndexOf("string.IsNullOrWhiteSpace", StringComparison.Ordinal);

        JToken result = await serve.RequestAsync("generalizeSelection", new { path = repo.PathOf(Validator), range = new { start = new { line, character }, end = new { line, character = character + 10 } } });

        result["alternatives"]!.Select(a => a["label"]!.Value<string>()).ShouldBe(["Warn on every string.IsNullOrWhiteSpace(...)", "Replace with value.IsBlank() everywhere"], result.ToString());
        result["alternatives"]![1]!["draft"]!["replace"]!.Value<string>().ShouldBe("$value$.IsBlank()");
    }

    [Fact]
    public async Task Given_a_draft_When_validating_and_running_its_examples_Then_problems_and_results_come_back()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);
        object draft = new { match = "System.DateTime.Now", examples = new { bad = "var t = DateTime.Now;", good = "var t = DateTime.UtcNow;" } };

        JToken validated = await serve.RequestAsync("validateRule", new { rule = draft });
        JToken examples = await serve.RequestAsync("runExamples", new { rule = draft });

        validated["valid"]!.Value<bool>().ShouldBeTrue(validated.ToString());
        examples["status"]!.Value<string>().ShouldBe("passed", examples.ToString());
    }

    [Fact]
    public async Task Given_discovery_When_dismissing_a_suggestion_Then_it_is_hidden_next_time()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);
        JToken first = await serve.RequestAsync("discover", new { });
        string id = first["suggestions"]![0]!["id"]!.Value<string>()!;
        first["suggestions"]![0]!["kind"]!.Value<string>().ShouldBe("inconsistency");

        await serve.RequestAsync("dismissSuggestion", new { id, reason = "both are fine" });
        JToken second = await serve.RequestAsync("discover", new { });

        second["suggestions"]!.Select(s => s["id"]!.Value<string>()).ShouldNotContain(id);
    }

    [Fact]
    public async Task Given_no_dismissed_file_yet_When_dismissing_Then_every_project_under_the_root_is_to_be_reloaded_once()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);
        JToken found = await serve.RequestAsync("discover", new { });
        string id = found["suggestions"]![0]!["id"]!.Value<string>()!;

        JToken first = await serve.RequestAsync("dismissSuggestion", new { id, reason = "both are fine" });
        JToken again = await serve.RequestAsync("dismissSuggestion", new { id, reason = "still fine" });

        File.Exists(repo.PathOf(".sagaro/dismissed.yaml")).ShouldBeTrue();
        first["projectsToReload"]!.Values<string>().ShouldBe([repo.PathOf("src/Shop.Core/Shop.Core.csproj"), repo.PathOf("src/Shop.Web/Shop.Web.csproj")]);
        again["projectsToReload"]!.Values<string>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_loaded_workspace_When_listing_projects_Then_each_has_its_assembly_name_and_csproj()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);

        JToken result = await serve.Rpc.InvokeWithCancellationAsync<JToken>("listProjects", [], TestContext.Current.CancellationToken);

        result["projects"]!.Select(p => (p["name"]!.Value<string>(), p["path"]!.Value<string>())).ShouldBe(
            [("Shop.Core", repo.PathOf("src/Shop.Core/Shop.Core.csproj")), ("Shop.Web", repo.PathOf("src/Shop.Web/Shop.Web.csproj"))]);
    }

    [Fact]
    public async Task Given_a_project_rule_file_When_reading_it_Then_the_draft_its_layer_and_project_come_back()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);

        JToken result = await serve.RequestAsync("readRule", new { path = repo.PathOf("src/Shop.Web/.sagaro/rules/SR0003-no-new-httpclient.yaml") });

        result["draft"]!["id"]!.Value<string>().ShouldBe("SR0003");
        result["draft"]!["examples"]!["bad"]!.Value<string>()!.ShouldContain("new System.Net.Http.HttpClient()");
        result["layer"]!.Value<string>().ShouldBe("project");
        result["projectPath"]!.Value<string>().ShouldBe(repo.PathOf("src/Shop.Web/Shop.Web.csproj"));
    }

    [Fact]
    public async Task Given_an_unsaved_buffer_When_generalizing_a_selection_in_it_Then_the_buffer_text_is_used()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);
        string buffer = repo.Read(Client).Replace("return \"unknown\";", "return Console.ReadLine() ?? \"unknown\";", StringComparison.Ordinal);
        await serve.Rpc.NotifyWithParameterObjectAsync("sagaro/didChange", new { path = repo.PathOf(Client), text = buffer });
        serve.Next("sagaro/solutionChanged");
        string[] lines = buffer.Split('\n');
        int line = Array.FindIndex(lines, l => l.Contains("Console.ReadLine", StringComparison.Ordinal));
        int character = lines[line].IndexOf("Console.ReadLine", StringComparison.Ordinal);

        JToken result = await serve.RequestAsync("generalizeSelection", new { path = repo.PathOf(Client), range = new { start = new { line, character }, end = new { line, character = character + 18 } } });

        result["draft"]!["match"]!.Value<string>().ShouldBe("System.Console.ReadLine()", result.ToString());
    }

    [Fact]
    public async Task Given_a_workspace_that_doesnt_exist_When_initializing_Then_workspace_loaded_carries_the_error()
    {
        await using ServeClient serve = ServeClient.Start();
        await serve.RequestAsync("initialize", new { workspace = Path.Combine(Path.GetTempPath(), "sagaro-missing-" + Guid.NewGuid().ToString("N")), clientName = "cli", protocolVersion = 1, watchFiles = false });

        JToken loaded = serve.Next("sagaro/workspaceLoaded");

        loaded["error"]!.Value<string>()!.ShouldContain("doesn't exist");
        await Should.ThrowAsync<RemoteInvocationException>(() => serve.RequestAsync("previewMatches", new { pattern = "System.DateTime.Now" }));
    }

    [Fact]
    public async Task Given_a_project_file_that_changes_during_a_reload_When_it_finishes_Then_the_projects_reload_again()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await using ServeClient serve = await StartAsync(repo);
        object changed = new { changes = new[] { new { path = repo.PathOf("Shop.slnx"), type = "changed" } } };

        await serve.Rpc.NotifyWithParameterObjectAsync("sagaro/didChangeWatchedFiles", changed);
        await serve.Rpc.NotifyWithParameterObjectAsync("sagaro/didChangeWatchedFiles", changed);

        serve.Next("sagaro/solutionChanged")["reason"]!.Value<string>().ShouldBe("projectReloaded");
        serve.Next("sagaro/solutionChanged")["reason"]!.Value<string>().ShouldBe("projectReloaded");
        (await serve.RequestAsync("listProjects", new { }))["projects"]!.Count().ShouldBe(2);
    }
}
