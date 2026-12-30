using Kvitton.Application.Receipts;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Export;

public interface IReceiptExportReadModel
{
    public Task<IReadOnlyList<ReceiptExportRow>> ReadForExportAsync(
        Guid userId,
        ReceiptStatus? status,
        ReceiptCategoryFilter category,
        CancellationToken cancellationToken = default);
}

public sealed record ReceiptExportRow(
    ReceiptId ReceiptId,
    DateOnly? TransactionDate,
    string? MerchantName,
    CategoryId? CategoryId,
    ReceiptStatus Status,
    string? CurrencyCode,
    decimal? Subtotal,
    decimal? Tax,
    decimal? Tip,
    decimal? Total,
    bool IsBusinessExpense,
    IReadOnlyList<ReceiptExportItemRow> Items);

public sealed record ReceiptExportItemRow(
    int SortOrder,
    string Description,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? TotalPrice,
    decimal? VatRate,
    string? ProductCode);
