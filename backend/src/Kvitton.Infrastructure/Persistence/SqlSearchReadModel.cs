using Kvitton.Application.Search;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlSearchReadModel : ISearchReadModel
{
    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private const string TotalAmountProperty =
        Configurations.ReceiptConfiguration.TotalAmountProperty;

    private readonly KvittonDbContext _context;

    public SqlSearchReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<MerchantSearchRow>> SearchMerchantsAsync(
        Guid userId,
        string term,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(term);

        return await Merchants(_context, userId, term)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ItemSearchRow>> SearchItemsAsync(
        Guid userId,
        string term,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(term);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        return await Items(_context, userId, term, limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ReceiptSearchRow>> SearchReceiptsByTotalAsync(
        Guid userId,
        decimal minInclusive,
        decimal maxExclusive,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minInclusive, maxExclusive);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        return await ReceiptsByTotal(_context, userId, minInclusive, maxExclusive, limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    internal static IQueryable<MerchantSearchRow> Merchants(
        KvittonDbContext context,
        Guid userId,
        string term)
    {
        ArgumentNullException.ThrowIfNull(context);

        return from receipt in context.Receipts
               where receipt.UserId == userId
                   && (receipt.Status == ReceiptStatus.Confirmed
                       || receipt.Status == ReceiptStatus.NeedsReview)
               from merchant in context.Merchants
               where merchant.Id == receipt.MerchantId
                   && merchant.CanonicalName.Contains(term)
               select new MerchantSearchRow(
                   merchant.Id,
                   merchant.CanonicalName,
                   merchant.City,
                   EF.Property<DateOnly?>(receipt, TransactionDateProperty),
                   EF.Property<decimal?>(receipt, TotalAmountProperty),
                   receipt.CurrencyCode);
    }

    internal static IQueryable<ItemSearchRow> Items(
        KvittonDbContext context,
        Guid userId,
        string term,
        int limit)
    {
        ArgumentNullException.ThrowIfNull(context);

        return (from item in context.Set<ReceiptItem>()
                join receipt in context.Receipts on item.ReceiptId equals receipt.Id
                where receipt.UserId == userId
                    && (receipt.Status == ReceiptStatus.Confirmed
                        || receipt.Status == ReceiptStatus.NeedsReview)
                    && item.Description.Contains(term)
                orderby EF.Property<DateOnly?>(receipt, TransactionDateProperty) descending,
                    receipt.Id,
                    item.SortOrder
                select new ItemSearchRow(
                    receipt.Id,
                    receipt.MerchantId,
                    item.Description,
                    EF.Property<DateOnly?>(receipt, TransactionDateProperty),
                    item.Quantity,
                    item.UnitPrice,
                    item.TotalPrice,
                    receipt.CurrencyCode))
            .Take(limit);
    }

    internal static IQueryable<ReceiptSearchRow> ReceiptsByTotal(
        KvittonDbContext context,
        Guid userId,
        decimal minInclusive,
        decimal maxExclusive,
        int limit)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .Where(receipt => receipt.UserId == userId
                && (receipt.Status == ReceiptStatus.Confirmed
                    || receipt.Status == ReceiptStatus.NeedsReview)
                && EF.Property<decimal?>(receipt, TotalAmountProperty) >= minInclusive
                && EF.Property<decimal?>(receipt, TotalAmountProperty) < maxExclusive)
            .OrderByDescending(receipt => EF.Property<DateOnly?>(receipt, TransactionDateProperty))
            .ThenBy(receipt => receipt.Id)
            .Select(receipt => new ReceiptSearchRow(
                receipt.Id,
                receipt.MerchantId,
                receipt.Status,
                EF.Property<DateOnly?>(receipt, TransactionDateProperty),
                EF.Property<decimal?>(receipt, TotalAmountProperty)!.Value,
                receipt.CurrencyCode))
            .Take(limit);
    }
}
