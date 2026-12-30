using Kvitton.Application.Common;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Categories;

public interface ICategoryRefreshService
{
    public Task<CategoryRefreshOutcome> RefreshBatchAsync(CancellationToken cancellationToken);
}

public sealed record CategoryRefreshOutcome(int Attempted, int Updated, bool Committed);

internal sealed class CategoryRefreshService(
    ICategoryRefreshSource source,
    ICategoryClassifier classifier,
    IUnitOfWork unitOfWork,
    IClock clock) : ICategoryRefreshService
{
    internal const int BatchSize = 50;

    public async Task<CategoryRefreshOutcome> RefreshBatchAsync(CancellationToken cancellationToken)
    {
        var owner = await source.FindNextOwnerAsync(cancellationToken).ConfigureAwait(false);
        if (owner is null)
        {
            return new(0, 0, true);
        }

        var candidates = await source.ListPendingAsync(owner.Value, BatchSize, cancellationToken).ConfigureAwait(false);
        var receipts = candidates.Where(receipt => receipt.UserId == owner && receipt.CanRefreshCategory)
            .Take(BatchSize).ToArray();
        if (receipts.Length == 0)
        {
            return new(0, 0, true);
        }

        var shops = await source.ListMerchantsAsync(
            receipts.Where(receipt => receipt.MerchantId is not null).Select(receipt => receipt.MerchantId!.Value).Distinct().ToArray(),
            cancellationToken).ConfigureAwait(false);
        var directory = shops.ToDictionary(merchant => merchant.Id);
        var updated = 0;
        foreach (var receipt in receipts)
        {
            var previous = receipt.CategoryId;
            var merchant = receipt.MerchantId is { } id ? directory.GetValueOrDefault(id) : null;
            await classifier.ClassifyAsync(receipt, merchant, clock.UtcNow, cancellationToken).ConfigureAwait(false);
            if (receipt.CategoryId != previous)
            {
                updated++;
            }
        }
        var committed = await unitOfWork.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return committed ? new(receipts.Length, updated, true) : new(0, 0, false);
    }
}
