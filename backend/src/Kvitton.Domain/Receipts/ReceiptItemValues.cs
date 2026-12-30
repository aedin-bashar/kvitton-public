namespace Kvitton.Domain.Receipts;

public sealed record ReceiptItemValues
{
    public const int MaxDescriptionLength = 300;

    public const int MaxProductCodeLength = 100;

    public const int QuantityScale = 3;

    public const int VatRateScale = 2;

    public const decimal MaxVatRate = 999.99m;

    private const decimal MaxQuantity = 999_999_999_999_999.999m;

    private const decimal MaxPrice = 9_999_999_999_999_999.99m;

    private ReceiptItemValues(
        string description,
        decimal? quantity,
        decimal? unitPrice,
        decimal? totalPrice,
        decimal? vatRate,
        string? productCode)
    {
        Description = description;
        Quantity = quantity;
        UnitPrice = unitPrice;
        TotalPrice = totalPrice;
        VatRate = vatRate;
        ProductCode = productCode;
    }

    public string Description { get; }

    public decimal? Quantity { get; }

    public decimal? UnitPrice { get; }

    public decimal? TotalPrice { get; }

    public decimal? VatRate { get; }

    public string? ProductCode { get; }

    public static ReceiptItemValues From(
        string description,
        decimal? quantity = null,
        decimal? unitPrice = null,
        decimal? totalPrice = null,
        decimal? vatRate = null,
        string? productCode = null)
    {
        ArgumentNullException.ThrowIfNull(description);

        var trimmedDescription = description.Trim();

        if (trimmedDescription.Length is 0)
        {
            throw new ArgumentException(
                "A line item needs a description — it is the one thing spec §7.4 requires of a row.",
                nameof(description));
        }

        if (trimmedDescription.Length > MaxDescriptionLength)
        {
            throw new ArgumentException(
                $"A description is at most {MaxDescriptionLength} characters (spec §7.4).",
                nameof(description));
        }

        var trimmedProductCode = productCode?.Trim();

        if (trimmedProductCode?.Length is 0)
        {
            trimmedProductCode = null;
        }

        if (trimmedProductCode is { Length: > MaxProductCodeLength })
        {
            throw new ArgumentException(
                $"An article number is at most {MaxProductCodeLength} characters (spec §7.4).",
                nameof(productCode));
        }

        EnsureFits(quantity, QuantityScale, MaxQuantity, nameof(quantity), "decimal(18,3)");
        EnsureFits(unitPrice, Money.Scale, MaxPrice, nameof(unitPrice), "decimal(18,2)");
        EnsureFits(totalPrice, Money.Scale, MaxPrice, nameof(totalPrice), "decimal(18,2)");
        EnsureFits(vatRate, VatRateScale, MaxVatRate, nameof(vatRate), "decimal(5,2)");

        if (vatRate is < 0m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(vatRate),
                vatRate,
                "A VAT rate is a percentage of nothing or more. A negative one is a misread, and "
                    + "spec §11.2 says a misread field is left empty rather than stored.");
        }

        return new ReceiptItemValues(
            trimmedDescription,
            quantity,
            unitPrice,
            totalPrice,
            vatRate,
            trimmedProductCode);
    }

    private static void EnsureFits(
        decimal? value,
        int scale,
        decimal maxMagnitude,
        string parameterName,
        string columnType)
    {
        if (value is not { } number)
        {
            return;
        }

        if (decimal.Round(number, scale) != number)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                number,
                $"{columnType} keeps {scale} decimal places. Round it where the extra precision is "
                    + "created, so the rounding is a decision somebody made.");
        }

        if (Math.Abs(number) > maxMagnitude)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                number,
                $"The value is larger than {columnType} can store (spec §7.4).");
        }
    }
}
