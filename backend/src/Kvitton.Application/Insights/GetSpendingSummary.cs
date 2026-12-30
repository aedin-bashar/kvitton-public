using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public sealed record GetSpendingSummary(Guid UserId, DateOnly? From, DateOnly? To)
    : IRequest<Result<SpendingSummaryView>>;

public sealed record SpendingSummaryView(
    DateOnly From,
    DateOnly To,
    string? CurrencyCode,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    decimal? AverageReceipt,
    decimal? MedianReceipt,
    decimal? LargestReceipt,
    ReceiptId? LargestReceiptId,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    decimal PreviousTotalSpent,
    int PreviousReceiptCount,
    decimal? ChangePercentage);
