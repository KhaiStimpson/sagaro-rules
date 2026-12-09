namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// The code under a <c>/rule</c> comment that the new rule bans: its text, the pattern, why it was picked and the other
/// candidates on those lines. <see cref="SyntaxOnly"/> is set when the code didn't bind and the pattern matches by name.
/// </summary>
public sealed record CodeSelection(string Code, string Match, bool SyntaxOnly, string Reason, IReadOnlyList<string> Alternatives);
