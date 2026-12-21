namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>The reactions the bot leaves on review comments.</summary>
public enum ReactionContent
{
    Eyes,
    Rocket,
    Confused,
    PlusOne,
}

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
}
