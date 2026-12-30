using Kvitton.Application.Insights;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlPlacesInsightsReadModel : IPlacesInsightsReadModel
{
    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private const string TotalAmountProperty =
        Configurations.ReceiptConfiguration.TotalAmountProperty;

    private readonly KvittonDbContext _context;

    public SqlPlacesInsightsReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<PlaceReceiptRow>> ReadAsync(
        Guid userId,
        CancellationToken cancellationToken = default,
        DateOnly? from = null, DateOnly? to = null) =>
        await CountedReceipts(_context, userId, from, to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    internal static IQueryable<PlaceReceiptRow> CountedReceipts(KvittonDbContext context, Guid userId,
        DateOnly? from = null, DateOnly? to = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .Where(receipt =>
                receipt.UserId == userId
                && (from == null || EF.Property<DateOnly?>(receipt, TransactionDateProperty) >= from)
                && (to == null || EF.Property<DateOnly?>(receipt, TransactionDateProperty) <= to)
                && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed))
            .Select(receipt => new PlaceReceiptRow(
                receipt.Id,
                receipt.MerchantId,
                EF.Property<DateOnly?>(receipt, TransactionDateProperty),
                EF.Property<decimal?>(receipt, TotalAmountProperty),
                receipt.CurrencyCode));
    }
}
