using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace Kvitton.Application.Common.Messaging;

internal sealed class Dispatcher : IDispatcher
{
    private static readonly ConcurrentDictionary<(Type Request, Type Response), object> Executors =
        new();

    private readonly IServiceProvider _services;

    public Dispatcher(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _services = services;
    }

    public Task<TResponse> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
        where TResponse : IFailable<TResponse>
    {
        ArgumentNullException.ThrowIfNull(request);

        var executor = (Executor<TResponse>)Executors.GetOrAdd(
            (request.GetType(), typeof(TResponse)),
            static key => Activator.CreateInstance(
                typeof(Executor<,>).MakeGenericType(key.Request, key.Response),
                nonPublic: true)!);

        return executor.ExecuteAsync(request, _services, cancellationToken);
    }

    private abstract class Executor<TResponse>
        where TResponse : IFailable<TResponse>
    {
        public abstract Task<TResponse> ExecuteAsync(
            IRequest<TResponse> request,
            IServiceProvider services,
            CancellationToken cancellationToken);
    }

    private sealed class Executor<TRequest, TResponse> : Executor<TResponse>
        where TRequest : IRequest<TResponse>
        where TResponse : IFailable<TResponse>
    {
        public override Task<TResponse> ExecuteAsync(
            IRequest<TResponse> request,
            IServiceProvider services,
            CancellationToken cancellationToken)
        {
            var typed = (TRequest)request;
            var handler = services.GetRequiredService<IRequestHandler<TRequest, TResponse>>();

            RequestHandlerDelegate<TResponse> next =
                token => handler.HandleAsync(typed, token);

            var behaviours = services
                .GetServices<IPipelineBehaviour<TRequest, TResponse>>()
                .ToArray();

            for (var index = behaviours.Length - 1; index >= 0; index--)
            {
                var behaviour = behaviours[index];
                var inner = next;

                next = token => behaviour.HandleAsync(typed, inner, token);
            }

            return next(cancellationToken);
        }
    }
}
