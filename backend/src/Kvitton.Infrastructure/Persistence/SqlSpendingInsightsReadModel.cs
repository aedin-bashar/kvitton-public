using Kvitton.Application.Insights;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlSpendingInsightsReadModel : ISpendingInsightsReadModel, ISpendingPeriodReader
{
    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private const string TotalAmountProperty =
        Configurations.ReceiptConfiguration.TotalAmountProperty;

    private const string TransactionTimeProperty =
        Configurations.ReceiptConfiguration.TransactionTimeProperty;

    private readonly KvittonDbContext _context;

    public SqlSpendingInsightsReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<SpendingReceiptRow>> ReadAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(to, from);

        return await CountedReceipts(_context, userId, from, to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<SpendingPeriod?> ReadPeriodAsync(Guid userId, CancellationToken cancellationToken) =>
        await CountedDates(_context, userId)
            .GroupBy(_ => 1)
            .Select(dates => new SpendingPeriod(dates.Min()!.Value, dates.Max()!.Value))
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<DateOnly?> ReadEarliestDateAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await CountedDates(_context, userId)
            .MinAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<MerchantFirstVisit>> ReadMerchantFirstVisitsAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await MerchantFirstVisits(_context, userId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    internal static IQueryable<SpendingReceiptRow> CountedReceipts(
        KvittonDbContext context,
        Guid userId,
        DateOnly from,
        DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .Where(receipt =>
                receipt.UserId == userId
                && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed)
                && EF.Property<decimal?>(receipt, TotalAmountProperty) != null
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty) != null
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value >= from
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value <= to)
            .Select(receipt => new SpendingReceiptRow(
                receipt.Id,
                EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value,
                EF.Property<decimal?>(receipt, TotalAmountProperty),
                receipt.CurrencyCode,

                receipt.CategoryId,

                receipt.MerchantId,

                EF.Property<TimeOnly?>(receipt, TransactionTimeProperty)));
    }

    internal static IQueryable<DateOnly?> CountedDates(KvittonDbContext context, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .Where(receipt =>
                receipt.UserId == userId
                && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed)
                && EF.Property<decimal?>(receipt, TotalAmountProperty) != null
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty) != null)
            .Select(receipt => EF.Property<DateOnly?>(receipt, TransactionDateProperty));
    }

    internal static IQueryable<MerchantFirstVisit> MerchantFirstVisits(
        KvittonDbContext context,
        Guid userId)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .Where(receipt =>
                receipt.UserId == userId
                && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed)
                && receipt.MerchantId != null
                && EF.Property<decimal?>(receipt, TotalAmountProperty) != null
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty) != null)
            .Select(receipt => new
            {
                MerchantId = receipt.MerchantId!.Value,
                Date = EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value,
            })
            .GroupBy(row => row.MerchantId)
            .Select(group => new MerchantFirstVisit(group.Key, group.Min(row => row.Date)));
    }
}
