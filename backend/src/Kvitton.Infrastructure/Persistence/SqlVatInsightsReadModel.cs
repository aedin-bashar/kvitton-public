using Kvitton.Application.Insights;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlVatInsightsReadModel : IVatInsightsReadModel
{
    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private const string TaxAmountProperty =
        Configurations.ReceiptConfiguration.TaxAmountProperty;

    private const string TipAmountProperty =
        Configurations.ReceiptConfiguration.TipAmountProperty;

    private readonly KvittonDbContext _context;

    public SqlVatInsightsReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<VatReceiptRow>> ReadReceiptsAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(to, from);

        return await Receipts(_context, userId, from, to, businessOnly)
            .Select(receipt => new VatReceiptRow(
                receipt.Id,
                EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value,
                EF.Property<decimal?>(receipt, TaxAmountProperty),
                EF.Property<decimal?>(receipt, TipAmountProperty),
                receipt.CurrencyCode,
                receipt.IsBusinessExpense))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<VatRateLineRow>> ReadRateLinesAsync(
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(to, from);

        return await RateLines(_context, userId, from, to, businessOnly)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    internal static IQueryable<Receipt> Receipts(
        KvittonDbContext context,
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matching = context.Receipts
            .Where(receipt =>
                receipt.UserId == userId
                && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed)
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty) != null
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value >= from
                && EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value <= to);

        return businessOnly
            ? matching.Where(receipt => receipt.IsBusinessExpense)
            : matching;
    }

    internal static IQueryable<VatRateLineRow> RateLines(
        KvittonDbContext context,
        Guid userId,
        DateOnly from,
        DateOnly to,
        bool businessOnly) =>
        Receipts(context, userId, from, to, businessOnly)
            .SelectMany(
                receipt => receipt.VatBreakdown,
                (receipt, vat) => new VatRateLineRow(receipt.Id, vat.Rate, vat.Amount));
}
