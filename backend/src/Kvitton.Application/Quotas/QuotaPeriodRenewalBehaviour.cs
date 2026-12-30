using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Quotas;

internal sealed class QuotaPeriodRenewalBehaviour<TRequest, TResponse>
    : IPipelineBehaviour<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IFailable<TResponse>
{
    private readonly IServiceProvider _services;

    public QuotaPeriodRenewalBehaviour(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _services = services;
    }

    public async Task<TResponse> HandleAsync(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(next);

        if (request is IRequiresCurrentQuotaPeriod)
        {
            var renewal = _services.GetRequiredService<IQuotaPeriodRenewalService>();
            var clock = _services.GetRequiredService<IClock>();

            await renewal
                .EnsureCurrentPeriodAsync(clock.UtcNow, cancellationToken)
                .ConfigureAwait(false);
        }

        return await next(cancellationToken).ConfigureAwait(false);
    }
}
