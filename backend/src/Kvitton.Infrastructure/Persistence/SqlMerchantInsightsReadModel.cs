using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlMerchantInsightsReadModel : IMerchantInsightsReadModel
{
    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private const string TotalAmountProperty =
        Configurations.ReceiptConfiguration.TotalAmountProperty;

    private readonly KvittonDbContext _context;

    public SqlMerchantInsightsReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<MerchantSpendingSnapshot?> FindAsync(
        Guid userId,
        MerchantId merchantId,
        int usualItemLimit,
        CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(usualItemLimit);

        var merchant = await _context.Merchants
            .AsNoTracking()
            .Where(m => m.Id == merchantId)
            .Select(m => new
            {
                m.CanonicalName,
                m.Address,
                m.PostalCode,
                m.City,
                m.Country,
            })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (merchant is null)
        {
            return null;
        }

        var receipts = await CountedReceipts(_context, userId, merchantId, from, to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (receipts.Count == 0)
        {
            return null;
        }

        var items = await UsualItemRows(_context, userId, merchantId, from, to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var dates = receipts
            .Select(receipt => receipt.Date)
            .Where(date => date is not null)
            .Select(date => date!.Value)
            .ToArray();

        var currencies = receipts
            .Select(receipt => receipt.CurrencyCode)
            .Where(code => code is not null)
            .Select(code => code!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return new MerchantSpendingSnapshot(
            merchant.CanonicalName,
            merchant.Address,
            merchant.PostalCode,
            merchant.City,
            merchant.Country?.Value,
            currencies.Length == 1 ? currencies[0] : null,
            receipts.Sum(receipt => receipt.Total ?? decimal.Zero),
            receipts.Count,
            dates.Length == 0 ? null : dates.Min(),
            dates.Length == 0 ? null : dates.Max(),
            UsualItems(items, usualItemLimit));
    }

    internal static IQueryable<MerchantReceiptRow> CountedReceipts(
        KvittonDbContext context,
        Guid userId,
        MerchantId merchantId,
        DateOnly? from = null, DateOnly? to = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .Where(receipt =>
                receipt.UserId == userId
                && (from == null || EF.Property<DateOnly?>(receipt, TransactionDateProperty) >= from)
                && (to == null || EF.Property<DateOnly?>(receipt, TransactionDateProperty) <= to)
                && receipt.MerchantId == merchantId
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty) != null
                && EF.Property<decimal?>(receipt, TotalAmountProperty) != null
                && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed))
            .Select(receipt => new MerchantReceiptRow(
                receipt.CurrencyCode,
                EF.Property<DateOnly?>(receipt, TransactionDateProperty),
                EF.Property<decimal?>(receipt, TotalAmountProperty)));
    }

    internal static IQueryable<MerchantItemRow> UsualItemRows(
        KvittonDbContext context,
        Guid userId,
        MerchantId merchantId,
        DateOnly? from = null, DateOnly? to = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var firstDay = from;
        var lastDay = to;

        return from item in context.Set<ReceiptItem>()
               join receipt in context.Receipts on item.ReceiptId equals receipt.Id
               where receipt.UserId == userId
                && (firstDay == null || EF.Property<DateOnly?>(receipt, TransactionDateProperty) >= firstDay)
                && (lastDay == null || EF.Property<DateOnly?>(receipt, TransactionDateProperty) <= lastDay)
                   && receipt.MerchantId == merchantId
                   && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed)
               select new MerchantItemRow(
                   item.Description,
                   item.UnitPrice,
                   item.TotalPrice,
                   EF.Property<DateOnly?>(receipt, TransactionDateProperty));
    }

    private static IReadOnlyList<MerchantUsualItem> UsualItems(
        IReadOnlyList<MerchantItemRow> rows,
        int limit) =>
    [
        .. rows
            .Where(row => !string.IsNullOrWhiteSpace(row.Description))
            .GroupBy(row => row.Description, StringComparer.Ordinal)
            .Select(group => new MerchantUsualItem(
                group.Key,
                group.Count(),
                group
                    .OrderByDescending(row => row.Date ?? DateOnly.MinValue)
                    .Select(row => row.UnitPrice)
                    .FirstOrDefault(price => price is not null)))
            .OrderByDescending(item => item.TimesBought)
            .ThenBy(item => item.Description, StringComparer.Ordinal)
            .Take(limit),
    ];
}

internal sealed record MerchantReceiptRow(string? CurrencyCode, DateOnly? Date, decimal? Total);

internal sealed record MerchantItemRow(
    string Description,
    decimal? UnitPrice,
    decimal? TotalPrice,
    DateOnly? Date);
