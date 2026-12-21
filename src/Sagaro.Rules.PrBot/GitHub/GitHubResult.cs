using System.Diagnostics.CodeAnalysis;

namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>A GitHub call's value, or the expected failure (not found, conflict, ...) as a value.</summary>
public sealed class GitHubResult<T>
{
    private GitHubResult(T? value, GitHubError? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public GitHubError? Error { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static GitHubResult<T> Success(T value) => new(value, null);

    public static GitHubResult<T> Failure(GitHubError error) => new(default, error);

    public static GitHubResult<T> Failure(GitHubErrorKind kind, string message) => new(default, new GitHubError(kind, message));
}

public sealed record GitHubError(GitHubErrorKind Kind, string Message);

public enum GitHubErrorKind
{
    NotFound,
    Conflict,
    Forbidden,
    Invalid,
    Unavailable,
}
