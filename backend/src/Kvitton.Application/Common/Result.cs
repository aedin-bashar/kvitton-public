namespace Kvitton.Application.Common;

public sealed record Result : IFailable<Result>
{
    private static readonly Result Succeeded = new(null);

    private readonly Error? _error;

    private Result(Error? error) => _error = error;

    public bool IsSuccess => _error is null;

    public bool IsFailure => _error is not null;

    public Error Error =>
        _error ?? throw new InvalidOperationException("A successful result carries no error.");

    public static Result Success() => Succeeded;

    public static Result Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new Result(error);
    }

    public static implicit operator Result(Error error) => Failure(error);

    public TOut Match<TOut>(Func<TOut> onSuccess, Func<Error, TOut> onFailure)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return _error is null ? onSuccess() : onFailure(_error);
    }

    public override string ToString() => _error is null ? "Success" : $"Failure({_error.Code})";
}

public sealed record Result<T> : IFailable<Result<T>>
{
    private readonly T? _value;
    private readonly Error? _error;

    private Result(T? value, Error? error)
    {
        _value = value;
        _error = error;
    }

    public bool IsSuccess => _error is null;

    public bool IsFailure => _error is not null;

    public T Value =>
        _error is null
            ? _value!
            : throw new InvalidOperationException(
                $"A failed result ({_error.Code}) carries no value.");

    public Error Error =>
        _error ?? throw new InvalidOperationException("A successful result carries no error.");

    public static Result<T> Success(T value)
    {
        if (value is null)
        {
            throw new ArgumentNullException(
                nameof(value),
                $"A successful Result<{typeof(T).Name}> must carry a value. Use the non-generic "
                + "Result for an operation that succeeds without producing one.");
        }

        return new Result<T>(value, null);
    }

    public static Result<T> Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new Result<T>(default, error);
    }

    public static implicit operator Result<T>(T value) => Success(value);

    public static implicit operator Result<T>(Error error) => Failure(error);

    public TOut Match<TOut>(Func<T, TOut> onSuccess, Func<Error, TOut> onFailure)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return _error is null ? onSuccess(_value!) : onFailure(_error);
    }

    public override string ToString() =>
        _error is null ? $"Success({_value})" : $"Failure({_error.Code})";
}
