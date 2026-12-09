using System.Text.Json;

namespace Sagaro.Rules.PrBot.Mining;

/// <summary>
/// Suggestions and proposed clusters in one JSON file, rewritten atomically (temp file + move) on every change. Enough
/// for one bot instance; several instances need a shared store behind <see cref="ISuggestionStore"/>.
/// </summary>
public sealed class JsonFileSuggestionStore(string path) : ISuggestionStore, IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task AddAsync(IReadOnlyList<StoredSuggestion> suggestions, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Contents contents = await ReadAsync(cancellationToken);
            SuggestionStoreRules.AddNew(contents.Suggestions, suggestions);
            await WriteAsync(contents, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<StoredSuggestion>> ListAsync(string repository, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return SuggestionStoreRules.Of((await ReadAsync(cancellationToken)).Suggestions, repository);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> WasProposedAsync(string repository, string clusterKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return (await ReadAsync(cancellationToken)).Proposed.Contains(Key(repository, clusterKey));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task MarkProposedAsync(string repository, string clusterKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Contents contents = await ReadAsync(cancellationToken);
            if (!contents.Proposed.Contains(Key(repository, clusterKey)))
            {
                contents.Proposed.Add(Key(repository, clusterKey));
                await WriteAsync(contents, cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private static string Key(string repository, string clusterKey) => repository.ToUpperInvariant() + "\n" + clusterKey;

    private async Task<Contents> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return new Contents([], []);
        }

        await using FileStream stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<Contents>(stream, Json, cancellationToken) ?? new Contents([], []);
    }

    private async Task WriteAsync(Contents contents, CancellationToken cancellationToken)
    {
        string? folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
        }

        string temp = path + ".tmp";
        await using (FileStream stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, contents, Json, cancellationToken);
        }

        File.Move(temp, path, overwrite: true);
    }

    private sealed record Contents(List<StoredSuggestion> Suggestions, List<string> Proposed);
}
