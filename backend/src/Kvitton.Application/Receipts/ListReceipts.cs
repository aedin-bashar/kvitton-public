using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record ListReceipts(
    Guid UserId,
    ReceiptStatus? Status,
    ReceiptCategoryFilter Category,
    ReceiptListOrder Order,
    int Page,
    int PageSize,
    MerchantId? Merchant = null,
    string? Search = null,
    DateOnly? From = null,
    DateOnly? To = null)
    : IRequest<Result<ReceiptListPage>>, IRequiresCurrentQuotaPeriod
{
    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    public int Skip => (int)Math.Min((long)(Page - 1) * PageSize, int.MaxValue);
}
