using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

public sealed record RequeueReceipt(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    ReceiptId ReceiptId) : IRequest<Result>;
