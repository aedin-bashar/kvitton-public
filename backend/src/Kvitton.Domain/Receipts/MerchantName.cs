using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Kvitton.Domain.Receipts;

public sealed record MerchantName
{
    public const int MaxLength = 200;

    private MerchantName(string value, string normalisedKey)
    {
        Value = value;
        NormalisedKey = normalisedKey;
    }

    public string Value { get; }

    public string NormalisedKey { get; }

    public static MerchantName From(string value) =>
        TryFrom(value, out var name)
            ? name
            : throw new ArgumentException(
                $"'{value}' is not a usable merchant name: it must contain at least one letter or "
                    + $"digit and be at most {MaxLength} characters.",
                nameof(value));

    public static bool TryFrom(string? value, [NotNullWhen(true)] out MerchantName? name)
    {
        name = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var display = CollapseWhitespace(value);

        if (display.Length > MaxLength)
        {
            return false;
        }

        var key = Normalise(display);

        if (key.Length is 0)
        {
            return false;
        }

        name = new MerchantName(display, key);

        return true;
    }

    public override string ToString() => Value;

    private static string CollapseWhitespace(string value)
    {
        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;

        foreach (var character in value)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static string Normalise(string display)
    {
        var builder = new StringBuilder(display.Length);
        var pendingSpace = false;

        foreach (var character in display.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                if (pendingSpace)
                {
                    builder.Append(' ');
                    pendingSpace = false;
                }

                builder.Append(character);
                continue;
            }

            pendingSpace = builder.Length > 0;
        }

        return builder.ToString();
    }
}
