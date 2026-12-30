namespace Kvitton.Application.Common.Messaging;

public delegate Task<TResponse> RequestHandlerDelegate<TResponse>(
    CancellationToken cancellationToken);

public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IFailable<TResponse>
{
    public Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken);
}
