namespace SirketKarnesi.Domain.Common;

/// <summary>Why an expected operation failed. The message never carries personal data.</summary>
public sealed record Error(string Code, string Message);

/// <summary>Outcome of an operation that can fail for an expected reason.</summary>
public sealed class Result<T>
{
    private readonly T? _value;

    private Result(T? value, Error? error)
    {
        _value = value;
        Error = error;
    }

    public Error? Error { get; }

    public bool IsSuccess => Error is null;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"A failed result has no value ({Error!.Code}).");

    public static Result<T> Success(T value) => new(value, null);

    public static Result<T> Failure(Error error) => new(default, error);
}
