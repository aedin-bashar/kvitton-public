namespace Kvitton.Application.Common.Messaging;

public interface IRequest<TResponse>
    where TResponse : IFailable<TResponse>;
