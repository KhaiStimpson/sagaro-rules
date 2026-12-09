namespace Sagaro.Rules.PrBot.Flows;

public enum ProposalStatus
{
    Opened,

    /// <summary>An existing rule already covers it; no PR.</summary>
    AlreadyExists,

    Failed,
}
