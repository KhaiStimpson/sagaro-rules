using System.Text.Json.Serialization;

namespace Sagaro.Rules.Cli.PrScan;

/// <summary>A review comment's author.</summary>
internal sealed class ReviewUser
{
    [JsonPropertyName("login")]
    public string Login { get; set; } = "";
}
