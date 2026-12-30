using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Merchants;

internal sealed class GetMerchantSpendingHandler
    : IRequestHandler<GetMerchantSpending, Result<MerchantSpendingView>>
{
    private readonly IMerchantInsightsReadModel _merchants;

    public GetMerchantSpendingHandler(IMerchantInsightsReadModel merchants)
    {
        ArgumentNullException.ThrowIfNull(merchants);

        _merchants = merchants;
    }

    public async Task<Result<MerchantSpendingView>> HandleAsync(
        GetMerchantSpending request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var snapshot = await _merchants
            .FindAsync(
                request.UserId,
                request.MerchantId,
                GetMerchantSpending.UsualItemCount,
                cancellationToken, request.From, request.To)
            .ConfigureAwait(false);

        if (snapshot is null)
        {
            return MerchantErrors.NotFound;
        }

        var averageBasket = snapshot.Visits == 0
            ? decimal.Zero
            : Math.Round(
                snapshot.TotalSpent / snapshot.Visits,
                2,
                MidpointRounding.ToEven);

        return new MerchantSpendingView(
            request.MerchantId.Value,
            snapshot.Name,
            snapshot.Address,
            snapshot.PostalCode,
            snapshot.City,
            snapshot.CountryCode,
            snapshot.CurrencyCode,
            snapshot.TotalSpent,
            snapshot.Visits,
            averageBasket,
            snapshot.FirstVisit,
            snapshot.LastVisit,
            snapshot.UsualItems);
    }
}
