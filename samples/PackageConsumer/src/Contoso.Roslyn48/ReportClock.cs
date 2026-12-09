namespace Contoso.Roslyn48;

public sealed class ReportClock
{
    public DateTime GeneratedAt() => DateTime.Now;                  // SR0100 (repo rule), reported by the 4.8 compiler
}
