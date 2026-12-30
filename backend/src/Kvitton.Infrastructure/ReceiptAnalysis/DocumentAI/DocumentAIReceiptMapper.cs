using System.Globalization;
using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;

namespace Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;

internal sealed class DocumentAIReceiptMapper : IDocumentAIReceiptMapper
{
    internal const string DefaultCurrencyCode = "SEK";

    private static readonly string[] OptionalFieldWarnings =
    [
        "Supplier organization number could not be determined.",
        "Document time could not be determined.",
        "Currency could not be determined.",
        "Subtotal could not be determined.",
        "Tax could not be determined.",
    ];

    public ExtractedReceipt Map(DocumentAIResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var currency = CurrencyOrDefault(response.Currency);

        return new ExtractedReceipt
        {
            HasDirectItemList = response.Metadata is
            {
                AnalysisRevision: >= 13,
                OcrProvider: "glm-ocr" or "qwen-vision",
            },
            AnalysisRevision = Math.Max(0, response.Metadata?.AnalysisRevision ?? 0),
            HasAnalysisWarnings = response.Warnings?.Any(IsRelevantWarning) == true,
            ReturnWindowDays = ReturnTerms.ReadDays(response.RawText),
            Merchant = MerchantField(response.Supplier?.Name),
            MerchantAddress = Address(response.Supplier?.Address),
            TransactionDate = response.Date is { } date
                ? ExtractedField<DateOnly>.Extracted(
                    date,
                    originalText: date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                : null,
            TransactionTime = response.Time is { } time
                ? ExtractedField<TimeOnly>.Extracted(
                    time,
                    originalText: time.ToString("HH:mm:ss", CultureInfo.InvariantCulture))
                : null,
            Subtotal = MoneyField(response.Subtotal, currency),
            TotalTax = MoneyField(response.Tax, currency),
            Total = MoneyField(response.Total, currency),
            Items = Items(response.Items, currency),
        };
    }

    private static bool IsRelevantWarning(string? warning) =>
        !string.IsNullOrWhiteSpace(warning)
        && !warning.Contains("address", StringComparison.OrdinalIgnoreCase)
        && !OptionalFieldWarnings.Contains(warning.Trim(), StringComparer.OrdinalIgnoreCase);

    private static ExtractedField<MerchantName>? MerchantField(string? text) =>
        MerchantName.TryFrom(text, out var merchant)
            ? ExtractedField<MerchantName>.Extracted(merchant, originalText: text!.Trim())
            : null;

    private static ExtractedMerchantAddress? Address(string? text)
    {
        var address = Text(text, Kvitton.Domain.Merchants.Merchant.AddressMaxLength);

        return address is null
            ? null
            : new ExtractedMerchantAddress(address, null, null, null, null);
    }

    private static ExtractedField<Money>? MoneyField(decimal? amount, string currency)
    {
        var money = MoneyValue(amount, currency);

        return money is null
            ? null
            : ExtractedField<Money>.Extracted(
                money,
                originalText: amount!.Value.ToString(CultureInfo.InvariantCulture));
    }

    private static Money? MoneyValue(decimal? amount, string currency)
    {
        if (amount is null)
        {
            return null;
        }

        try
        {
            return Money.From(
                decimal.Round(amount.Value, Money.Scale, MidpointRounding.AwayFromZero),
                currency);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static IReadOnlyList<ExtractedLineItem> Items(
        IReadOnlyList<DocumentAILineItem>? source,
        string currency)
    {
        if (source is null || source.Count is 0)
        {
            return [];
        }

        var items = new List<ExtractedLineItem>(source.Count);

        foreach (var sourceItem in source)
        {
            var description = Text(sourceItem.Description, ReceiptItemValues.MaxDescriptionLength);
            if (description is null)
            {
                continue;
            }

            items.Add(new ExtractedLineItem
            {
                Description = description,
                Quantity = Quantity(sourceItem.Quantity),
                UnitPrice = MoneyValue(sourceItem.UnitPrice, currency),
                TotalPrice = MoneyValue(sourceItem.TotalPrice, currency),
            });
        }

        return items;
    }

    private static decimal? Quantity(decimal? value)
    {
        if (value is null)
        {
            return null;
        }

        var rounded = decimal.Round(
            value.Value,
            ReceiptItemValues.QuantityScale,
            MidpointRounding.AwayFromZero);

        try
        {
            _ = ReceiptItemValues.From("item", quantity: rounded);
            return rounded;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static string CurrencyOrDefault(string? currency)
    {
        var candidate = currency?.Trim();

        return candidate is { Length: Money.CurrencyCodeLength }
            && candidate.All(char.IsAsciiLetter)
                ? candidate.ToUpperInvariant()
                : DefaultCurrencyCode;
    }

    private static string? Text(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
