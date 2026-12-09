using System.IO.Compression;
using System.Xml.Linq;

namespace Sagaro.Rules.Package.Tests.Infrastructure;

internal sealed record Nuspec(XElement Metadata)
{
    public string Version => Value("version");

    public string Value(string name) => Metadata.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value ?? "";

    public XElement? Element(string name) => Metadata.Elements().FirstOrDefault(e => e.Name.LocalName == name);
}

internal static class NuspecReader
{
    public static Nuspec Read(ZipArchive archive)
    {
        ZipArchiveEntry entry = archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase) && !e.FullName.Contains('/', StringComparison.Ordinal));
        using Stream stream = entry.Open();
        XDocument document = XDocument.Load(stream);
        XElement metadata = document.Root!.Elements().Single(e => e.Name.LocalName == "metadata");
        return new Nuspec(metadata);
    }
}
