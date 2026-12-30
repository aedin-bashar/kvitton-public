using Kvitton.Application.Insights;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlItemInsightsReadModel : IItemInsightsReadModel
{
    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private readonly KvittonDbContext _context;

    public SqlItemInsightsReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<ItemLineRow>> ReadAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(to, from);

        return await CountedLines(_context, userId, from, to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ItemPriceRow>> ReadPriceHistoryAsync(
        Guid userId,
        string normalisedName,
        MerchantId? merchantId,
        CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(normalisedName);

        return await PurchasesOf(_context, userId, normalisedName, merchantId, from, to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    internal static IQueryable<ItemLineRow> CountedLines(
        KvittonDbContext context,
        Guid userId,
        DateOnly from,
        DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(context);

        var firstDay = from;
        var lastDay = to;

        return from item in context.Set<ReceiptItem>()
               join receipt in context.Receipts on item.ReceiptId equals receipt.Id
               where receipt.UserId == userId
                   && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed)
                   && EF.Property<DateOnly?>(receipt, TransactionDateProperty) != null
                   && EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value >= firstDay
                   && EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value <= lastDay
               select new ItemLineRow(
                   receipt.Id,
                   item.NormalisedName,
                   item.Description,
                   EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value,
                   item.Quantity,
                   item.UnitPrice,
                   item.TotalPrice,
                   receipt.CurrencyCode);
    }

    internal static IQueryable<ItemPriceRow> PurchasesOf(
        KvittonDbContext context,
        Guid userId,
        string normalisedName,
        MerchantId? merchantId,
        DateOnly? from = null, DateOnly? to = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var firstDay = from;
        var lastDay = to;

        var purchases =
            from item in context.Set<ReceiptItem>()
            join receipt in context.Receipts on item.ReceiptId equals receipt.Id
            where receipt.UserId == userId
                && (firstDay == null || EF.Property<DateOnly?>(receipt, TransactionDateProperty) >= firstDay)
                && (lastDay == null || EF.Property<DateOnly?>(receipt, TransactionDateProperty) <= lastDay)
                && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed)
                && item.NormalisedName == normalisedName
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty) != null
            select new
            {
                item.Description,
                receipt.MerchantId,
                Date = EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value,
                item.Quantity,
                item.UnitPrice,
                item.TotalPrice,
                receipt.CurrencyCode,
            };

        if (merchantId is { } shop)
        {
            purchases = purchases.Where(purchase => purchase.MerchantId == shop);
        }

        return purchases.Select(purchase => new ItemPriceRow(
            purchase.Description,
            purchase.MerchantId,
            purchase.Date,
            purchase.Quantity,
            purchase.UnitPrice,
            purchase.TotalPrice,
            purchase.CurrencyCode));
    }
}
