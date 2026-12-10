namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>
/// A restored, git-initialized copy of <c>Fixtures/Shop</c> (origin <c>github.com/contoso/shop</c>) and a store with one
/// rule per layer plus a shadowed one, for tests that only read them.
/// </summary>
public sealed class SharedStoreShop : IAsyncLifetime
{
    private FixtureRepo? _repo;
    private StoreHome? _store;

    internal FixtureRepo Repo => _repo ?? throw new InvalidOperationException("Not initialized.");

    internal StoreHome Store => _store ?? throw new InvalidOperationException("Not initialized.");

    public async ValueTask InitializeAsync()
    {
        _repo = await FixtureRepo.CreateAsync("Shop");
        await _repo.InitGitAsync();
        _repo.Write("src/Shop.Web/Logging.cs", "namespace Shop.Web;\n\npublic static class Logging\n{\n    public static void Log(string message) => System.Console.WriteLine(message);\n\n    public static System.Guid Id() => System.Guid.NewGuid();\n}\n");
        _store = new StoreHome();
        _store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)", examplesBad: "System.Console.WriteLine(\"hi\");", examplesGood: "var x = 1;");
        _store.Rule($"repos/{StoreHome.ShopKey}/rules", "SR4002", "System.Guid.NewGuid()");
        _store.Rule($"repos/{StoreHome.ShopKey}/projects/src/Shop.Core/rules", "SR4003", "System.DateTime.Today");
        _store.Rule("global/rules", "SR0002", "System.Math.Abs($x$)");
    }

    public async ValueTask DisposeAsync()
    {
        _store?.Dispose();
        if (_repo is not null)
        {
            await _repo.DisposeAsync();
        }
    }
}
