using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Merchants;

public sealed record GeocodePendingMerchants : IRequest<Result<GeocodedMerchants>>;

public sealed record GeocodedMerchants(int Succeeded, int NotFound, int Failed)
{
    public int Count => Succeeded + NotFound + Failed;
}
