using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

public sealed record ListAdminReceipts(
    ReceiptStatus? Status,
    Guid? UserId,
    ReceiptListOrder Order,
    int Page,
    int PageSize)
    : IRequest<Result<AdminReceiptPage>>
{
    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    public int Skip => (int)Math.Min((long)(Page - 1) * PageSize, int.MaxValue);
}
