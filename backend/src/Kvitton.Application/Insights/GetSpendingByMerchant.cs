using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public sealed record GetSpendingByMerchant(Guid UserId, DateOnly? From, DateOnly? To, int Top)
    : IRequest<Result<MerchantBreakdownView>>
{
    public const int DefaultTop = 10;

    public const int MaximumTop = 100;
}

public sealed record MerchantBreakdownView(
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    int ReceiptsWithoutMerchant,
    int MerchantCount,
    IReadOnlyList<MerchantSpendingSlice> Merchants,
    IReadOnlyList<NewMerchant> NewMerchants,
    int NewMerchantCount);

public sealed record MerchantSpendingSlice(
    MerchantId MerchantId,
    string? Name,
    decimal TotalSpent,
    int Visits,
    decimal AverageBasket);

public sealed record NewMerchant(MerchantId MerchantId, string? Name, DateOnly FirstVisit);
