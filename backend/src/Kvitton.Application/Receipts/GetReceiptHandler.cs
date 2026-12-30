using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

internal sealed class GetReceiptHandler : IRequestHandler<GetReceipt, Result<ReceiptDetail>>
{
    private readonly IReceiptRepository _receipts;
    private readonly IReceiptDuplicateFlagStore _flags;
    private readonly ICategoryRepository _categories;
    private readonly IMerchantRepository _merchants;
    private readonly ReceiptReanalysisAvailability _availability;

    public GetReceiptHandler(
        IReceiptRepository receipts,
        IReceiptDuplicateFlagStore flags,
        ICategoryRepository categories,
        IMerchantRepository merchants,
        ReceiptReanalysisAvailability? availability = null)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        ArgumentNullException.ThrowIfNull(flags);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(merchants);

        _receipts = receipts;
        _flags = flags;
        _categories = categories;
        _merchants = merchants;
        _availability = availability ?? new(false);
    }

    public async Task<Result<ReceiptDetail>> HandleAsync(
        GetReceipt request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var receipt = await _receipts
            .FindAsync(request.Id, request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (receipt is null)
        {
            return ReceiptErrors.NotFound;
        }

        var duplicates = await _flags
            .ListAsync(request.Id, cancellationToken)
            .ConfigureAwait(false);

        var category = receipt.CategoryId is { } categoryId
            ? await _categories.FindAsync(categoryId, cancellationToken).ConfigureAwait(false)
            : null;

        var merchant = receipt.MerchantId is { } merchantId
            ? (await _merchants.ListByIdsAsync([merchantId], cancellationToken).ConfigureAwait(false))
                .SingleOrDefault()
            : null;
        var address = merchant is null ? null : string.Join(
            ", ", new[] { merchant.Address, merchant.PostalCode, merchant.City }
                .Where(part => !string.IsNullOrWhiteSpace(part)));

        return ReceiptDetail.Of(receipt, duplicates, category) with
        {
            MerchantAddress = string.IsNullOrWhiteSpace(address) ? null : address,
            Reanalysis = receipt.Reanalysis with
            {
                Eligible = _availability.Enabled && ReceiptReanalysis.CanRequestManually(receipt.Status)
                    && (await _receipts.WithStoredImagesAsync(request.UserId, [receipt.Id], cancellationToken)
                        .ConfigureAwait(false)).Count != 0,
            },
        };
    }
}
