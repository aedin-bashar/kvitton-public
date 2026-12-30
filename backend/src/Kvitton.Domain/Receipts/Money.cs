using System.Globalization;

namespace Kvitton.Domain.Receipts;

public sealed record Money
{
    public const int Scale = 2;

    public const int CurrencyCodeLength = 3;

    private const decimal MaxMagnitude = 9_999_999_999_999_999.99m;

    private Money(decimal amount, string currencyCode)
    {
        Amount = amount;
        CurrencyCode = currencyCode;
    }

    public decimal Amount { get; }

    public string CurrencyCode { get; }

    public static Money From(decimal amount, string currencyCode)
    {
        var normalisedCurrency = NormaliseCurrency(currencyCode);

        if (decimal.Round(amount, Scale) != amount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount),
                amount,
                $"An amount may carry at most {Scale} decimal places. Round it where the extra "
                    + "precision is created, so the rounding is a decision somebody made.");
        }

        if (Math.Abs(amount) > MaxMagnitude)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount),
                amount,
                "The amount is larger than decimal(18,2) can store (spec §7.2).");
        }

        return new Money(amount, normalisedCurrency);
    }

    public static Money Zero(string currencyCode) => new(decimal.Zero, NormaliseCurrency(currencyCode));

    public static Money operator +(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        EnsureSameCurrency(left, right);

        return From(left.Amount + right.Amount, left.CurrencyCode);
    }

    public static Money operator -(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        EnsureSameCurrency(left, right);

        return From(left.Amount - right.Amount, left.CurrencyCode);
    }

    public static Money operator -(Money value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return new Money(-value.Amount, value.CurrencyCode);
    }

    public Money Add(Money other) => this + other;

    public Money Subtract(Money other) => this - other;

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Amount:0.00} {CurrencyCode}");

    private static string NormaliseCurrency(string currencyCode)
    {
        ArgumentNullException.ThrowIfNull(currencyCode);

        var trimmed = currencyCode.Trim();

        if (trimmed.Length != CurrencyCodeLength || !trimmed.All(char.IsAsciiLetter))
        {
            throw new ArgumentException(
                $"'{currencyCode}' is not an ISO 4217 alphabetic currency code — "
                    + $"{CurrencyCodeLength} letters, such as SEK.",
                nameof(currencyCode));
        }

        return trimmed.ToUpperInvariant();
    }

    private static void EnsureSameCurrency(Money left, Money right)
    {
        if (!string.Equals(left.CurrencyCode, right.CurrencyCode, StringComparison.Ordinal))
        {
            throw new CurrencyMismatchException(left.CurrencyCode, right.CurrencyCode);
        }
    }
}
