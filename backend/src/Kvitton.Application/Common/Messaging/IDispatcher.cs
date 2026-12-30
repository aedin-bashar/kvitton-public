namespace Kvitton.Application.Common.Messaging;

public interface IDispatcher
{
    public Task<TResponse> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
        where TResponse : IFailable<TResponse>;
}
