using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Insights;

public sealed record GetSpendingByCategory(Guid UserId, DateOnly? From, DateOnly? To)
    : IRequest<Result<CategoryBreakdownView>>;

public sealed record CategoryBreakdownView(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string? CurrencyCode,
    decimal TotalSpent,
    int ReceiptCount,
    int ReceiptsWithoutTotal,
    IReadOnlyList<CategorySpendingSlice> Categories);

public sealed record CategorySpendingSlice(
    CategoryId? CategoryId,
    string? Key,
    string? NameSv,
    string? NameEn,
    string? IconName,
    string? ColorHex,
    decimal TotalSpent,
    int ReceiptCount,
    decimal? SharePercentage,
    decimal PreviousTotalSpent,
    int PreviousReceiptCount,
    decimal ChangeAmount,
    decimal? ChangePercentage);
