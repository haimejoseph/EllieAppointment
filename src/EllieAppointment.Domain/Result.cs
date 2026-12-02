namespace EllieAppointment.Domain;

/// <summary>
/// The outcome of an operation that can fail for normal reasons (a taken slug, a rule that forbids the change).
/// The error is a sentence fit to show the user. Programming errors still throw.
/// </summary>
public record Result
{
    protected Result(string? error) => Error = error;

    public static Result Success { get; } = new((string?)null);

    public string? Error { get; }

    public bool Succeeded => Error is null;

    public static Result Failure(string error) => new(error);

    public static Result<T> Of<T>(T value) => new(value, null);

    public static Result<T> Failure<T>(string error) => new(default, error);
}

public sealed record Result<T> : Result
{
    internal Result(T? value, string? error)
        : base(error) => Value = value;

    /// <summary>Set when <see cref="Result.Succeeded"/>.</summary>
    public T? Value { get; }
}
