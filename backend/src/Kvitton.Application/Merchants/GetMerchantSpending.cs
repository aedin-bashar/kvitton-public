using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Merchants;

namespace Kvitton.Application.Merchants;

public sealed record GetMerchantSpending(Guid UserId, MerchantId MerchantId, DateOnly? From = null, DateOnly? To = null)
    : IRequest<Result<MerchantSpendingView>>
{
    public const int UsualItemCount = 5;
}

public sealed record MerchantSpendingView(
    Guid MerchantId,
    string Name,
    string? Address,
    string? PostalCode,
    string? City,
    string? CountryCode,
    string? CurrencyCode,
    decimal TotalSpent,
    int Visits,
    decimal AverageBasket,
    DateOnly? FirstVisit,
    DateOnly? LastVisit,
    IReadOnlyList<MerchantUsualItem> UsualItems);

public sealed record MerchantUsualItem(string Description, int TimesBought, decimal? LastPrice);
