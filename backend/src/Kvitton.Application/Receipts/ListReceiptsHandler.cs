using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

internal sealed class ListReceiptsHandler : IRequestHandler<ListReceipts, Result<ReceiptListPage>>
{
    private readonly IReceiptRepository _receipts;
    private readonly ReceiptReanalysisAvailability _availability;

    public ListReceiptsHandler(IReceiptRepository receipts, ReceiptReanalysisAvailability? availability = null)
    {
        ArgumentNullException.ThrowIfNull(receipts);

        _receipts = receipts;
        _availability = availability ?? new(false);
    }

    public async Task<Result<ReceiptListPage>> HandleAsync(
        ListReceipts request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var page = await _receipts
            .ListAsync(
                request.UserId,
                request.Status,
                request.Category,
                request.Order,
                request.Skip,
                request.PageSize,
                cancellationToken,
                request.Merchant,
                ReceiptTextSearch.From(request.Search),
                request.From,
                request.To)
            .ConfigureAwait(false);

        var candidates = page.Items.Where(item => ReceiptReanalysis.CanRequestManually(item.Status))
            .Select(item => item.Id).ToArray();
        var available = _availability.Enabled && candidates.Length > 0
            ? await _receipts.WithStoredImagesAsync(request.UserId, candidates, cancellationToken).ConfigureAwait(false)
            : [];

        return page with
        {
            Items = [.. page.Items.Select(item => item with
            { Reanalysis = item.Reanalysis is { } info ? info with { Eligible = available.Contains(item.Id) } : null })],
        };
    }
}
