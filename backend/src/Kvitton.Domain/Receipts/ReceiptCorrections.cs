namespace Kvitton.Domain.Receipts;

public sealed record ReceiptItemCorrection(Guid? Id, ReceiptItemValues Values);

public sealed record ReceiptCorrections
{
    public MerchantName? Merchant { get; init; }

    public DateOnly? TransactionDate { get; init; }

    public TimeOnly? TransactionTime { get; init; }

    public string? CurrencyCode { get; init; }

    public decimal? Subtotal { get; init; }

    public decimal? TotalTax { get; init; }

    public decimal? Tip { get; init; }

    public decimal? Total { get; init; }

    public IReadOnlyList<ReceiptItemCorrection> Items { get; init; } = [];
}
