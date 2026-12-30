using Kvitton.Application.Categories;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlCategoryRefreshSource(KvittonDbContext context) : ICategoryRefreshSource
{
    public async Task<IReadOnlyList<Merchant>> ListMerchantsAsync(IReadOnlyCollection<MerchantId> ids, CancellationToken cancellationToken) =>
        await context.Merchants.Where(merchant => ids.Contains(merchant.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Guid?> FindNextOwnerAsync(CancellationToken cancellationToken) =>
        await Pending(context).AsNoTracking().Select(receipt => (Guid?)receipt.UserId).Distinct()
            .OrderBy(owner => owner).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Receipt>> ListPendingAsync(Guid userId, int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return await Pending(context).Where(receipt => receipt.UserId == userId)
            .OrderBy(receipt => receipt.CreatedAtUtc).ThenBy(receipt => receipt.Id)
            .Take(Math.Min(limit, 50)).Include(receipt => receipt.Items).AsSplitQuery()
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static IQueryable<Receipt> Pending(KvittonDbContext context) => context.Receipts.Where(receipt =>
        !receipt.CategoryProtectedByUser
        && receipt.CategoryClassificationRevision < Receipt.CurrentCategoryClassificationRevision
        && (receipt.CategoryId == null || receipt.CategoryId == Category.FallbackId)
        && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed));
}
