using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record RequeueWaitingReceipts : IRequest<Result<RequeuedWaitingReceipts>>;

public sealed record RequeuedWaitingReceipts(int Count);
