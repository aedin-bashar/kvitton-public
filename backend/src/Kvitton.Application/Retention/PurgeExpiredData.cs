using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Retention;

public sealed record PurgeExpiredData : IRequest<Result<PurgedExpiredData>>;

public sealed record PurgedExpiredData(int ReceiptsErased, int RefreshTokensErased)
{
    public bool RemovedNothing => ReceiptsErased is 0 && RefreshTokensErased is 0;
}
