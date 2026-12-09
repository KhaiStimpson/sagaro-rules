namespace Bookings.Domain.Common;

public enum ErrorKind
{
    None,
    Validation,
    NotFound,
    Conflict,
}

/// <summary>An expected failure: a stable code for clients and a sentence for people.</summary>
public sealed record Error(string Code, string Description, ErrorKind Kind)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorKind.None);

    public static Error Validation(string code, string description) => new(code, description, ErrorKind.Validation);

    public static Error NotFound(string code, string description) => new(code, description, ErrorKind.NotFound);

    public static Error Conflict(string code, string description) => new(code, description, ErrorKind.Conflict);
}
