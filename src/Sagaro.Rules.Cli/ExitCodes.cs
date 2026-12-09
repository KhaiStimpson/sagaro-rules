namespace Sagaro.Rules.Cli;

/// <summary>What <c>sagaro-rules</c> exits with (docs/cli.md).</summary>
internal static class ExitCodes
{
    /// <summary>Everything passed, or the command did what was asked.</summary>
    public const int Ok = 0;

    /// <summary>A rule example failed, a rule file is broken, or there are new violations of an error rule.</summary>
    public const int Failed = 1;

    /// <summary>The command line or the repo's configuration is wrong (unknown id, two solutions to choose from, ...).</summary>
    public const int UsageError = 2;

    /// <summary>The solution or project didn't load.</summary>
    public const int LoadFailed = 3;
}
