using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminMerchantsHandler
    : IRequestHandler<ListAdminMerchants, Result<AdminMerchantPage>>
{
    private readonly IAdminMerchantReadModel _merchants;

    public ListAdminMerchantsHandler(IAdminMerchantReadModel merchants)
    {
        ArgumentNullException.ThrowIfNull(merchants);

        _merchants = merchants;
    }

    public async Task<Result<AdminMerchantPage>> HandleAsync(
        ListAdminMerchants request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var page = await _merchants
            .ListAsync(
                new AdminMerchantListCriteria(
                    request.Filter,
                    request.Search,
                    request.Skip,
                    request.PageSize),
                cancellationToken)
            .ConfigureAwait(false);

        return page;
    }
}
