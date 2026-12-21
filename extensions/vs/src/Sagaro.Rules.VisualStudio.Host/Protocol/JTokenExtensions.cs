using Newtonsoft.Json.Linq;

namespace Sagaro.Rules.VisualStudio.Host.Protocol;

/// <summary>Reading JSON from the page or the server, which may not have the expected shape.</summary>
internal static class JTokenExtensions
{
    /// <summary>The property's text; null when it is missing or not a string (a number isn't converted).</summary>
    public static string? StringOrNull(this JToken? token, string property) =>
        token?[property] is JValue { Type: JTokenType.String } value ? (string?)value : null;
}
