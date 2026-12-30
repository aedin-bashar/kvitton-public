using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record ResolveReceiptDuplicate(
    Guid UserId,
    ReceiptId Id,
    ReceiptId MatchedReceiptId,
    DuplicateResolution Resolution) : IRequest<Result>;
