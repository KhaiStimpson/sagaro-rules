namespace Sagaro.Rules.Cli.Serve;

/// <summary>What a changed file means to the server.</summary>
internal enum ChangeKind
{
    Ignored,
    Source,
    Rules,
    Project,
}
