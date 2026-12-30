namespace Kvitton.Domain.Receipts;

public sealed record VatBreakdown
{
    private const int AmountScale = 2;

    private const int RateScale = 2;

    private const decimal MaxRate = 999.99m;

    private const decimal MaxAmount = 9_999_999_999_999_999.99m;

    private VatBreakdown(decimal? rate, decimal amount, decimal? confidence)
    {
        Rate = rate;
        Amount = amount;
        Confidence = confidence;
    }

    public decimal? Rate { get; }

    public decimal Amount { get; }

    public decimal? Confidence { get; }

    public static VatBreakdown From(decimal? rate, decimal amount, decimal? confidence)
    {
        if (rate is { } percent && (percent < decimal.Zero || percent > MaxRate))
        {
            throw new ArgumentOutOfRangeException(
                nameof(rate),
                rate,
                "A VAT rate is a non-negative percentage that fits decimal(5,2) (spec §7.4).");
        }

        if (rate is { } value && decimal.Round(value, RateScale) != value)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rate),
                rate,
                $"A VAT rate may carry at most {RateScale} decimal places (spec §7.4).");
        }

        if (decimal.Round(amount, AmountScale) != amount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount),
                amount,
                $"A VAT amount may carry at most {AmountScale} decimal places (spec §7.2).");
        }

        if (Math.Abs(amount) > MaxAmount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount),
                amount,
                "The amount is larger than decimal(18,2) can store (spec §7.2).");
        }

        if (confidence is < 0m or > 1m)
        {
            throw new ArgumentOutOfRangeException(
                nameof(confidence),
                confidence,
                "A confidence is a fraction from 0 to 1, as the provider reports it.");
        }

        return new VatBreakdown(rate, amount, confidence);
    }
}
