using Newtonsoft.Json.Linq;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Server;
using Sagaro.Rules.VisualStudio.Tests.Infrastructure;

namespace Sagaro.Rules.VisualStudio.Tests;

/// <summary>
/// The extension's real launch path (locator → <see cref="ProcessServerLauncher"/> → <see cref="ServerSession"/>) against
/// the published server (artifacts/server, <c>dotnet publish src/Sagaro.Rules.Cli -c Release -p:PublishProfile=server</c>)
/// and samples/Contoso.Orders. Skipped when the server hasn't been published.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RealServerIntegrationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    [Fact]
    public async Task The_published_server_initializes_lists_rules_and_previews_matches_on_Contoso_Orders()
    {
        string repo = FindRepoRoot();
        string serverDirectory = Path.Combine(repo, "artifacts", "server");
        if (!File.Exists(Path.Combine(serverDirectory, ServerLocator.ServerAssemblyName)))
        {
            Assert.Skip("Publish the server first: dotnet publish src/Sagaro.Rules.Cli -c Release -p:PublishProfile=server");
        }

        string project = Path.Combine(repo, "samples", "Contoso.Orders", "Contoso.Orders.csproj");
        RecordingListener listener = new();
        using ServerSession session = new(
            new ProcessServerLauncher(),
            workingDirectory => ServerLocator.Resolve(
                ServerLocatorInputs.FromEnvironment(configuredPath: null, serverDirectory, workingDirectory), File.Exists),
            listener);
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(Timeout);

        try
        {
            await session.StartAsync(project, cts.Token);

            session.ServerInfo.ShouldNotBeNull(string.Join("\n", listener.Log));
            session.ServerInfo.ProtocolVersion.ShouldBe(2);
            HostCapabilities.LayersOf(session.ServerInfo).ShouldContain("repo");
            session.Supports("previewMatches").ShouldBeTrue();
            session.Supports("listRules").ShouldBeTrue();

            JToken rules = (await session.RequestAsync("listRules", new JObject(), cts.Token))!;
            string[] ids = [.. rules["rules"]!.Select(r => (string)r["id"]!)];
            ids.ShouldContain("SR0002"); // repo layer: samples/.sagaro/rules
            ids.ShouldContain("SR0003"); // project layer: samples/Contoso.Orders/.sagaro/rules

            JToken preview = (await session.RequestAsync(
                "previewMatches", JObject.Parse("""{ "pattern": "System.DateTime.Now", "maxResults": 50 }"""), cts.Token))!;
            ((JArray)preview["errors"]!).ShouldBeEmpty();
            ((int)preview["totalMatches"]!).ShouldBeGreaterThanOrEqualTo(1, string.Join("\n", listener.Log));
            JToken match = preview["matches"]!.First(m => ((string)m["path"]!).EndsWith("OrderService.cs", StringComparison.OrdinalIgnoreCase));
            ((string?)match["text"]).ShouldBe("DateTime.Now");
            ((int)match["range"]!["start"]!["line"]!).ShouldBe(14); // zero-based

            listener.Notifications.Select(n => n.Method).ShouldContain("sagaro/workspaceLoaded");
            JToken loaded = listener.Notifications.First(n => n.Method == "sagaro/workspaceLoaded").Params!;
            loaded["error"].ShouldBeNull();
            ((int)loaded["projectCount"]!).ShouldBeGreaterThanOrEqualTo(1);
            session.Snapshot.Status.ShouldBe(ServerStatus.Ready);
        }
        finally
        {
            await session.StopAsync();
        }

        session.IsRunning.ShouldBeFalse();
        listener.Crashes.ShouldBeEmpty();
    }

    private static string FindRepoRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "SagaroRules.sln")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory ?? throw new InvalidOperationException("SagaroRules.sln not found above " + AppContext.BaseDirectory);
    }
}
