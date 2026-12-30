using Kvitton.Application.Returns;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlOpenReturnsReadModel : IOpenReturnsReadModel
{
    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private const string TotalAmountProperty =
        Configurations.ReceiptConfiguration.TotalAmountProperty;

    private const string MerchantNameRawProperty =
        Configurations.ReceiptConfiguration.MerchantNameRawProperty;

    private readonly KvittonDbContext _context;

    public SqlOpenReturnsReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<OpenReturnRow>> ReadOpenAsync(
        Guid userId,
        DateOnly asOf,
        CancellationToken cancellationToken = default) =>
        await OpenReturns(_context, userId, asOf)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    internal static IQueryable<OpenReturnRow> OpenReturns(
        KvittonDbContext context,
        Guid userId,
        DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Receipts
            .Where(receipt =>
                receipt.UserId == userId
                && (receipt.Status == ReceiptStatus.NeedsReview || receipt.Status == ReceiptStatus.Confirmed)
                && receipt.ReturnWindowDays > 0
                && receipt.ReturnDeadlineDate != null
                && receipt.ReturnDeadlineDate >= asOf)
            .OrderBy(receipt => receipt.ReturnDeadlineDate)
            .ThenBy(receipt => receipt.Id)
            .Select(receipt => new OpenReturnRow(
                receipt.Id,
                EF.Property<string?>(receipt, MerchantNameRawProperty),
                EF.Property<DateOnly?>(receipt, TransactionDateProperty)!.Value,
                EF.Property<decimal?>(receipt, TotalAmountProperty),
                receipt.CurrencyCode,
                receipt.ReturnDeadlineDate!.Value));
    }
}
