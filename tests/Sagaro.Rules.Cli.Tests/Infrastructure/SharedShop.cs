namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>One restored copy of <c>Fixtures/Shop</c> for tests that only read it (a class fixture).</summary>
public sealed class SharedShop : IAsyncLifetime
{
    private FixtureRepo? _repo;

    internal FixtureRepo Repo => _repo ?? throw new InvalidOperationException("Not initialized.");

    public async ValueTask InitializeAsync() => _repo = await FixtureRepo.CreateAsync("Shop");

    public async ValueTask DisposeAsync()
    {
        if (_repo is not null)
        {
            await _repo.DisposeAsync();
        }
    }
}
