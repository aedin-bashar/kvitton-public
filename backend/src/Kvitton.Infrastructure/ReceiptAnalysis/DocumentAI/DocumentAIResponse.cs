using System.Text.Json.Serialization;

namespace Kvitton.Infrastructure.ReceiptAnalysis.DocumentAI;

internal sealed record DocumentAIResponse
{
    [JsonPropertyName("source")]
    public DocumentAISource? Source { get; init; }

    [JsonPropertyName("document_type")]
    public string? DocumentType { get; init; }

    [JsonPropertyName("supplier")]
    public DocumentAISupplier? Supplier { get; init; }

    [JsonPropertyName("customer")]
    public DocumentAICustomer? Customer { get; init; }

    [JsonPropertyName("document_number")]
    public string? DocumentNumber { get; init; }

    [JsonPropertyName("date")]
    public DateOnly? Date { get; init; }

    [JsonPropertyName("time")]
    public TimeOnly? Time { get; init; }

    [JsonPropertyName("due_date")]
    public DateOnly? DueDate { get; init; }

    [JsonPropertyName("payment")]
    public DocumentAIPayment? Payment { get; init; }

    [JsonPropertyName("currency")]
    public string? Currency { get; init; }

    [JsonPropertyName("subtotal")]
    public decimal? Subtotal { get; init; }

    [JsonPropertyName("tax")]
    public decimal? Tax { get; init; }

    [JsonPropertyName("total")]
    public decimal? Total { get; init; }

    [JsonPropertyName("items")]
    public IReadOnlyList<DocumentAILineItem>? Items { get; init; }

    [JsonPropertyName("raw_text")]
    public string? RawText { get; init; }

    [JsonPropertyName("warnings")]
    public IReadOnlyList<string>? Warnings { get; init; }

    [JsonPropertyName("metadata")]
    public DocumentAIMetadata? Metadata { get; init; }
}

internal sealed record DocumentAISource
{
    [JsonPropertyName("filename")]
    public string? Filename { get; init; }

    [JsonPropertyName("page_count")]
    public int PageCount { get; init; }
}

internal sealed record DocumentAISupplier
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("organization_number")]
    public string? OrganizationNumber { get; init; }

    [JsonPropertyName("vat_number")]
    public string? VatNumber { get; init; }

    [JsonPropertyName("address")]
    public string? Address { get; init; }
}

internal sealed record DocumentAICustomer
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("organization_number")]
    public string? OrganizationNumber { get; init; }

    [JsonPropertyName("address")]
    public string? Address { get; init; }
}

internal sealed record DocumentAIPayment
{
    [JsonPropertyName("ocr_number")]
    public string? OcrNumber { get; init; }

    [JsonPropertyName("bankgiro")]
    public string? Bankgiro { get; init; }

    [JsonPropertyName("plusgiro")]
    public string? Plusgiro { get; init; }

    [JsonPropertyName("iban")]
    public string? Iban { get; init; }
}

internal sealed record DocumentAILineItem
{
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("quantity")]
    public decimal? Quantity { get; init; }

    [JsonPropertyName("unit_price")]
    public decimal? UnitPrice { get; init; }

    [JsonPropertyName("total_price")]
    public decimal? TotalPrice { get; init; }
}

internal sealed record DocumentAIMetadata
{
    [JsonPropertyName("analysis_revision")]
    public int AnalysisRevision { get; init; }

    [JsonPropertyName("ocr_provider")]
    public string? OcrProvider { get; init; }

    [JsonPropertyName("parser_version")]
    public string? ParserVersion { get; init; }
}
