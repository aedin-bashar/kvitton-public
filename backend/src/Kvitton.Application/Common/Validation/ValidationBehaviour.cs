using FluentValidation;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Common.Validation;

internal sealed class ValidationBehaviour<TRequest, TResponse>
    : IPipelineBehaviour<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IFailable<TResponse>
{
    private readonly IValidator<TRequest>[] _validators;

    public ValidationBehaviour(IEnumerable<IValidator<TRequest>> validators)
    {
        ArgumentNullException.ThrowIfNull(validators);

        _validators = [.. validators];
    }

    public async Task<TResponse> HandleAsync(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(next);

        var context = new ValidationContext<TRequest>(request);

        foreach (var validator in _validators)
        {
            var result = await validator
                .ValidateAsync(context, cancellationToken)
                .ConfigureAwait(false);

            if (!result.IsValid)
            {
                return TResponse.Failure(ValidationErrors.Failed);
            }
        }

        return await next(cancellationToken).ConfigureAwait(false);
    }
}
