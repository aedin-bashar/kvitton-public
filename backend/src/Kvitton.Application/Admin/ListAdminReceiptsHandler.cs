using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminReceiptsHandler
    : IRequestHandler<ListAdminReceipts, Result<AdminReceiptPage>>
{
    private readonly IAdminReceiptReadModel _receipts;

    public ListAdminReceiptsHandler(IAdminReceiptReadModel receipts)
    {
        ArgumentNullException.ThrowIfNull(receipts);

        _receipts = receipts;
    }

    public async Task<Result<AdminReceiptPage>> HandleAsync(
        ListAdminReceipts request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var page = await _receipts
            .ListAsync(
                new AdminReceiptListCriteria(
                    request.Status,
                    request.UserId,
                    request.Order,
                    request.Skip,
                    request.PageSize),
                cancellationToken)
            .ConfigureAwait(false);

        return page;
    }
}
