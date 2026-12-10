using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>A temp user store (<c>SAGARO_HOME</c>) for one test, deleted on dispose.</summary>
internal sealed class StoreHome : IDisposable
{
    public StoreHome()
    {
        Home = Path.Combine(Path.GetTempPath(), "sagaro-home-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Home);
        Layout = new StoreLayout(Home);
    }

    public string Home { get; }

    public StoreLayout Layout { get; }

    public const string ShopKey = "github.com/contoso/shop";

    public string Write(string relative, string text)
    {
        string path = Path.Combine(Home, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    public bool Exists(string relative) => File.Exists(Path.Combine(Home, relative.Replace('/', Path.DirectorySeparatorChar)));

    public string Read(string relative) => File.ReadAllText(Path.Combine(Home, relative.Replace('/', Path.DirectorySeparatorChar))).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>A store rule file: <c>global/rules/...</c>, <c>repos/&lt;key&gt;/rules/...</c> or <c>repos/&lt;key&gt;/projects/&lt;folder&gt;/rules/...</c>.</summary>
    public string Rule(string folder, string id, string match, string? replace = null, string severity = "warning", string? examplesBad = null, string? examplesGood = null)
    {
        string text = $"id: {id}\ntitle: \"Rule {id}\"\nseverity: {severity}\nmessage: \"Store rule {id}\"\nmatch: \"{match.Replace("\"", "\\\"", StringComparison.Ordinal)}\"\n"
            + (replace is null ? "" : $"replace: \"{replace}\"\n")
            + (examplesBad is null ? "" : $"examples:\n  bad: |\n    {examplesBad}\n" + (examplesGood is null ? "" : $"  good: |\n    {examplesGood}\n"));
        return Write($"{folder}/{id}-rule.yaml", text);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Home, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
