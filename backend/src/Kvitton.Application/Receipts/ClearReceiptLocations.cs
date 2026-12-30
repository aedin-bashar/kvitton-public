using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record ClearedReceiptLocations(int Count);

public sealed record ClearReceiptLocations(Guid UserId) : IRequest<Result<ClearedReceiptLocations>>;
