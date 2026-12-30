using Kvitton.Domain.Receipts;

namespace Kvitton.Application.ReceiptAnalysis;

public sealed record ExtractedMerchantAddress(
    string? StreetAddress,
    string? PostalCode,
    string? City,
    string? CountryCode,
    decimal? Confidence);

public sealed record ExtractedVatDetail(
    decimal? Rate,
    Money Amount,
    decimal? Confidence);

public sealed record ExtractedLineItem
{
    public required string Description { get; init; }

    public decimal? Quantity { get; init; }

    public Money? UnitPrice { get; init; }

    public Money? TotalPrice { get; init; }

    public string? ProductCode { get; init; }

    public decimal? Confidence { get; init; }
}

public sealed record ExtractedReceipt
{
    public int AnalysisRevision { get; init; }
    public bool HasAnalysisWarnings { get; init; }

    public ExtractedField<MerchantName>? Merchant { get; init; }

    public ExtractedMerchantAddress? MerchantAddress { get; init; }

    public ExtractedField<string>? MerchantPhoneNumber { get; init; }

    public int? ReturnWindowDays { get; init; }

    public ExtractedField<DateOnly>? TransactionDate { get; init; }

    public ExtractedField<TimeOnly>? TransactionTime { get; init; }

    public ExtractedField<Money>? Subtotal { get; init; }

    public ExtractedField<Money>? TotalTax { get; init; }

    public ExtractedField<Money>? Tip { get; init; }

    public ExtractedField<Money>? Total { get; init; }

    public IReadOnlyList<ExtractedVatDetail> TaxDetails { get; init; } = [];

    public bool HasDirectItemList { get; init; }

    public IReadOnlyList<ExtractedLineItem> Items { get; init; } = [];
}
