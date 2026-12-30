using Kvitton.Domain.Categories;
using Kvitton.Domain.Common;

namespace Kvitton.Domain.Receipts;

public sealed class ReceiptItem : Entity<Guid>
{
    private ReceiptItem()
    {
    }

    private ReceiptItem(
        Guid id,
        ReceiptId receiptId,
        ReceiptItemValues values,
        decimal? confidence,
        int sortOrder,
        bool wasUserCorrected)
        : base(id)
    {
        ReceiptId = receiptId;
        Confidence = confidence;
        SortOrder = sortOrder;
        WasUserCorrected = wasUserCorrected;

        Apply(values);
    }

    public ReceiptId ReceiptId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public string? NormalisedName { get; private set; }

    public decimal? Quantity { get; private set; }

    public decimal? UnitPrice { get; private set; }

    public decimal? TotalPrice { get; private set; }

    public decimal? VatRate { get; private set; }

    public string? ProductCode { get; private set; }

    public decimal? Confidence { get; private set; }

    public int SortOrder { get; private set; }

    public bool WasUserCorrected { get; private set; }

    public CategoryId? CategoryId { get; private set; }

    public ReceiptItemValues Values => ReceiptItemValues.From(
        Description,
        Quantity,
        UnitPrice,
        TotalPrice,
        VatRate,
        ProductCode);

    internal static ReceiptItem Extracted(
        ReceiptId receiptId,
        ReceiptItemValues values,
        decimal? confidence,
        int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(values);
        EnsureConfidence(confidence);
        EnsureSortOrder(sortOrder);

        return new ReceiptItem(
            Guid.NewGuid(),
            receiptId,
            values,
            confidence,
            sortOrder,
            wasUserCorrected: false);
    }

    internal static ReceiptItem EnteredByUser(
        ReceiptId receiptId,
        ReceiptItemValues values,
        int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(values);
        EnsureSortOrder(sortOrder);

        return new ReceiptItem(
            Guid.NewGuid(),
            receiptId,
            values,
            confidence: null,
            sortOrder,
            wasUserCorrected: true);
    }

    internal void CorrectTo(ReceiptItemValues values, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(values);
        EnsureSortOrder(sortOrder);

        if (values != Values)
        {
            Apply(values);
            WasUserCorrected = true;
        }

        SortOrder = sortOrder;
    }

    internal bool MatchesExtraction(ReceiptItemValues candidate)
    {
        if (WasUserCorrected || TotalPrice is null || candidate.TotalPrice != TotalPrice)
        {
            return false;
        }

        if (ProductCode is not null)
        {
            return ProductCode == candidate.ProductCode;
        }

        // A price alone does not identify a product. Allow OCR noise after the first word.
        return NormalisedName is not null
            && NormalisedItemName.TryFrom(candidate.Description, out var name)
            && NormalisedName.Split(' ', 2)[0] == name.Value.Split(' ', 2)[0];
    }

    internal void RefreshExtraction(ReceiptItemReading reading, int sortOrder)
    {
        EnsureConfidence(reading.Confidence);
        EnsureSortOrder(sortOrder);
        Apply(reading.Values);
        Confidence = reading.Confidence;
        SortOrder = sortOrder;
    }

    internal void RefineExtractedDescription(ReceiptItemReading candidate)
    {
        if (WasUserCorrected || Description.Length > 6 || candidate.Values.Description.Length <= 6
            || (ProductCode is not null && candidate.Values.ProductCode is not null
                && ProductCode != candidate.Values.ProductCode))
        {
            return;
        }

        Apply(ReceiptItemValues.From(candidate.Values.Description, Quantity, UnitPrice, TotalPrice, VatRate, ProductCode));
        Confidence = candidate.Confidence;
    }

    internal void Categorize(CategoryId? categoryId) => CategoryId = categoryId;

    private void Apply(ReceiptItemValues values)
    {
        Description = values.Description;
        NormalisedName = NormalisedItemName.TryFrom(values.Description, out var normalised)
            ? normalised.Value
            : null;
        Quantity = values.Quantity;
        UnitPrice = values.UnitPrice;
        TotalPrice = values.TotalPrice;
        VatRate = values.VatRate;
        ProductCode = values.ProductCode;
    }

    private static void EnsureConfidence(decimal? confidence)
    {
        if (confidence is < 0m or > 1m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(confidence),
                confidence,
                "A confidence is a fraction from 0 to 1, as the provider reports it.");
        }
    }

    private static void EnsureSortOrder(int sortOrder)
    {
        if (sortOrder < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sortOrder),
                sortOrder,
                "A line's position on a receipt counts from zero.");
        }
    }
}
