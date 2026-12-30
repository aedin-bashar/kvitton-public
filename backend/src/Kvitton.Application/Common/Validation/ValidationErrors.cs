namespace Kvitton.Application.Common.Validation;

public static class ValidationErrors
{
    public static Error Failed { get; } = Error.From("validation.failed");
}
