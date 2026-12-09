namespace Sagaro.Rules.PrBot.Flows;

public enum CommentCommandKind
{
    /// <summary>No <c>/rule</c> line: the bot stays quiet (suggestions are mined after merge).</summary>
    None,

    /// <summary><c>/rule warn|error|info "message"</c> without a suggestion block: ban the code under the comment.</summary>
    Ban,

    /// <summary><c>/rule replace</c> (or a severity command) with a suggestion block: a replace rule.</summary>
    Replace,

    /// <summary><c>/rule replace</c> but no suggestion block to take the replacement from.</summary>
    ReplaceWithoutSuggestion,

    /// <summary>A <c>/rule</c> line the bot doesn't understand.</summary>
    Invalid,
}
