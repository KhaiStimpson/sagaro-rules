namespace Sagaro.Rules.PrBot.GitHub;

public static class ReactionContents
{
    /// <summary>The REST API's name for the reaction, e.g. <c>eyes</c> or <c>+1</c>.</summary>
    public static string ApiName(this ReactionContent content) => content switch
    {
        ReactionContent.Eyes => "eyes",
        ReactionContent.Rocket => "rocket",
        ReactionContent.Confused => "confused",
        _ => "+1",
    };

    public static ReactionContent? FromApiName(string name) => name switch
    {
        "eyes" => ReactionContent.Eyes,
        "rocket" => ReactionContent.Rocket,
        "confused" => ReactionContent.Confused,
        "+1" => ReactionContent.PlusOne,
        _ => null,
    };

    public static string Emoji(this ReactionContent content) => content switch
    {
        ReactionContent.Eyes => "👀",
        ReactionContent.Rocket => "🚀",
        ReactionContent.Confused => "😕",
        _ => "👍",
    };
}
