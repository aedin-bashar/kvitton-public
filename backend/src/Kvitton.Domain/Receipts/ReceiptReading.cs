namespace Kvitton.Domain.Receipts;

public sealed record ReceiptItemReading(ReceiptItemValues Values, decimal? Confidence);

public sealed record ReceiptReading
{
    public ExtractedField<MerchantName>? Merchant { get; init; }

    public int? ReturnWindowDays { get; init; }

    public ExtractedField<DateOnly>? TransactionDate { get; init; }

    public ExtractedField<TimeOnly>? TransactionTime { get; init; }

    public ExtractedField<Money>? Subtotal { get; init; }

    public ExtractedField<Money>? TotalTax { get; init; }

    public ExtractedField<Money>? Tip { get; init; }

    public ExtractedField<Money>? Total { get; init; }

    public string? ItemCurrencyCode { get; init; }

    public bool HasDirectItemList { get; init; }

    public IReadOnlyList<ReceiptItemReading> Items { get; init; } = [];

    public IReadOnlyList<VatBreakdown> VatBreakdown { get; init; } = [];
}
