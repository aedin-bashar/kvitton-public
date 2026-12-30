using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public static class ReceiptReadings
{
    public static ReceiptReading From(ExtractedReceipt extraction)
    {
        ArgumentNullException.ThrowIfNull(extraction);

        var currency = CurrencyOf(extraction);
        if (extraction.HasDirectItemList && currency is null)
        {
            currency = extraction.Items.Select(item => item.TotalPrice?.CurrencyCode ?? item.UnitPrice?.CurrencyCode)
                .FirstOrDefault(code => code is not null);
        }

        return new ReceiptReading
        {
            Merchant = extraction.Merchant,
            ReturnWindowDays = extraction.ReturnWindowDays,
            TransactionDate = extraction.TransactionDate,
            TransactionTime = extraction.TransactionTime,
            Subtotal = InCurrency(extraction.Subtotal, currency),
            TotalTax = InCurrency(extraction.TotalTax, currency),
            Tip = InCurrency(extraction.Tip, currency),
            Total = InCurrency(extraction.Total, currency),
            ItemCurrencyCode = extraction.HasDirectItemList ? currency : null,
            HasDirectItemList = extraction.HasDirectItemList,
            Items = [.. extraction.Items.Select(item => Line(item, currency))],
            VatBreakdown =
            [
                .. extraction.TaxDetails
                    .Where(detail => InReceiptCurrency(detail.Amount, currency))
                    .Select(detail => VatBreakdown.From(
                        detail.Rate,
                        detail.Amount.Amount,
                        detail.Confidence)),
            ],
        };
    }

    private static bool InReceiptCurrency(Money amount, string? currency) =>
        currency is not null
        && string.Equals(amount.CurrencyCode, currency, StringComparison.Ordinal);

    private static string? CurrencyOf(ExtractedReceipt extraction) =>
        extraction.Total?.Value.CurrencyCode
        ?? extraction.Subtotal?.Value.CurrencyCode
        ?? extraction.TotalTax?.Value.CurrencyCode
        ?? extraction.Tip?.Value.CurrencyCode;

    private static ExtractedField<Money>? InCurrency(ExtractedField<Money>? field, string? currency) =>
        field is not null
        && currency is not null
        && string.Equals(field.Value.CurrencyCode, currency, StringComparison.Ordinal)
            ? field
            : null;

    private static ReceiptItemReading Line(ExtractedLineItem item, string? currency) =>
        new(
            ReceiptItemValues.From(
                item.Description,
                item.Quantity,
                AmountIn(item.UnitPrice, currency),
                AmountIn(item.TotalPrice, currency),
                vatRate: null,
                item.ProductCode),
            item.Confidence);

    private static decimal? AmountIn(Money? money, string? currency) =>
        money is not null
        && currency is not null
        && string.Equals(money.CurrencyCode, currency, StringComparison.Ordinal)
            ? money.Amount
            : null;
}
