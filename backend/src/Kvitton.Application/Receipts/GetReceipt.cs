using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record GetReceipt(Guid UserId, ReceiptId Id) : IRequest<Result<ReceiptDetail>>;

public sealed record ReceiptDetail(
    ReceiptId Id,
    ReceiptStatus Status,
    ReceiptWaitingReason? WaitingReason,
    ReceiptFailureReason? FailureReason,
    DateTimeOffset? WaitingSinceUtc,
    DateTimeOffset? NextAutomaticRetryAtUtc,
    DateTimeOffset UploadedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    string? CurrencyCode,
    ExtractedField<MerchantName>? Merchant,
    ExtractedField<DateOnly>? TransactionDate,
    ExtractedField<TimeOnly>? TransactionTime,
    ExtractedField<Money>? Subtotal,
    ExtractedField<Money>? TotalTax,
    ExtractedField<Money>? Tip,
    ExtractedField<Money>? Total,
    TotalsCheck TotalsCheck,
    IReadOnlyList<ReceiptDetailItem> Items,
    IReadOnlyList<DuplicateFlag> Duplicates,
    ReceiptCategoryView? Category,
    Guid? MerchantId,
    bool IsBusinessExpense,
    string? MerchantAddress = null,
    ReceiptReanalysis? Reanalysis = null)
{
    public static ReceiptDetail Of(
        Receipt receipt,
        IReadOnlyList<DuplicateFlag> duplicates,
        Category? category)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentNullException.ThrowIfNull(duplicates);

        return new ReceiptDetail(
            receipt.Id,
            receipt.Status,
            receipt.WaitingReason,
            receipt.FailureReason,
            receipt.WaitingSinceUtc,
            receipt.NextAutomaticRetryAtUtc,
            receipt.CreatedAtUtc,
            receipt.UpdatedAtUtc,
            receipt.ConfirmedAtUtc,
            receipt.CurrencyCode,
            receipt.Merchant,
            receipt.TransactionDate,
            receipt.TransactionTime,
            receipt.Subtotal,
            receipt.TotalTax,
            receipt.Tip,
            receipt.Total,

            receipt.TotalsCheck,

            [.. receipt.Items.Select(ReceiptDetailItem.Of)],

            duplicates,

            category is null ? null : ReceiptCategoryView.Of(category),

            receipt.MerchantId?.Value,

            receipt.IsBusinessExpense);
    }
}

public sealed record ReceiptCategoryView(
    Guid Id,
    string Key,
    string NameSv,
    string NameEn,
    string IconName,
    string ColorHex)
{
    public static ReceiptCategoryView Of(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);

        return new ReceiptCategoryView(
            category.Id.Value,
            category.Key,
            category.NameSv,
            category.NameEn,
            category.IconName,
            category.ColorHex);
    }
}

public sealed record ReceiptDetailItem(
    Guid Id,
    ReceiptItemValues Values,
    decimal? Confidence,
    int SortOrder,
    bool WasUserCorrected)
{
    public static ReceiptDetailItem Of(ReceiptItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return new ReceiptDetailItem(
            item.Id,
            item.Values,
            item.Confidence,
            item.SortOrder,
            item.WasUserCorrected);
    }
}
