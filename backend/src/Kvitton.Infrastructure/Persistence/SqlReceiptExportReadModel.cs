using Kvitton.Application.Export;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlReceiptExportReadModel : IReceiptExportReadModel
{
    private const string TransactionDateProperty =
        Configurations.ReceiptConfiguration.TransactionDateProperty;

    private const string MerchantNameRawProperty =
        Configurations.ReceiptConfiguration.MerchantNameRawProperty;

    private const string SubtotalAmountProperty =
        Configurations.ReceiptConfiguration.SubtotalAmountProperty;

    private const string TaxAmountProperty =
        Configurations.ReceiptConfiguration.TaxAmountProperty;

    private const string TipAmountProperty =
        Configurations.ReceiptConfiguration.TipAmountProperty;

    private const string TotalAmountProperty =
        Configurations.ReceiptConfiguration.TotalAmountProperty;

    private readonly KvittonDbContext _context;

    public SqlReceiptExportReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<ReceiptExportRow>> ReadForExportAsync(
        Guid userId,
        ReceiptStatus? status,
        ReceiptCategoryFilter category,
        CancellationToken cancellationToken = default) =>
        await Exported(_context, userId, status, category)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    internal static IQueryable<ReceiptExportRow> Exported(
        KvittonDbContext context,
        Guid userId,
        ReceiptStatus? status,
        ReceiptCategoryFilter category)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matching = context.Receipts.Where(receipt => receipt.UserId == userId);

        if (status is { } wanted)
        {
            matching = matching.Where(receipt => receipt.Status == wanted);
        }

        matching = category.Kind switch
        {
            ReceiptCategoryFilterKind.Uncategorised =>
                matching.Where(receipt => receipt.CategoryId == null),
            ReceiptCategoryFilterKind.Specific =>
                FiledUnder(matching, category.CategoryId!.Value),
            _ => matching,
        };

        return matching
            .OrderBy(receipt => EF.Property<DateOnly?>(receipt, TransactionDateProperty))
            .ThenBy(receipt => receipt.Id)
            .Select(receipt => new ReceiptExportRow(
                receipt.Id,
                EF.Property<DateOnly?>(receipt, TransactionDateProperty),
                EF.Property<string?>(receipt, MerchantNameRawProperty),
                receipt.CategoryId,
                receipt.Status,
                receipt.CurrencyCode,
                EF.Property<decimal?>(receipt, SubtotalAmountProperty),
                EF.Property<decimal?>(receipt, TaxAmountProperty),
                EF.Property<decimal?>(receipt, TipAmountProperty),
                EF.Property<decimal?>(receipt, TotalAmountProperty),
                receipt.IsBusinessExpense,
                receipt.Items
                    .OrderBy(item => item.SortOrder)
                    .Select(item => new ReceiptExportItemRow(
                        item.SortOrder,
                        item.Description,
                        item.Quantity,
                        item.UnitPrice,
                        item.TotalPrice,
                        item.VatRate,
                        item.ProductCode))
                    .ToList()));
    }

    private static IQueryable<Receipt> FiledUnder(IQueryable<Receipt> matching, CategoryId categoryId) =>
        matching.Where(receipt => receipt.CategoryId == categoryId);
}
