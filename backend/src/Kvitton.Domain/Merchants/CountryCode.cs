using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Kvitton.Domain.Merchants;

public sealed record CountryCode
{
    public const int Length = 2;

    private const int Alpha3Length = 3;

    private static readonly FrozenDictionary<string, string> Alpha2ByAlpha3 = BuildRegionTable();

    private CountryCode(string value) => Value = value;

    public string Value { get; }

    public static CountryCode From(string value) =>
        TryFrom(value, out var code)
            ? code
            : throw new ArgumentException(
                $"'{value}' is not an ISO 3166-1 country code this runtime recognises.",
                nameof(value));

    public static bool TryFrom(string? value, [NotNullWhen(true)] out CountryCode? code)
    {
        code = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();

        if (!trimmed.All(char.IsAsciiLetter))
        {
            return false;
        }

        var upper = trimmed.ToUpperInvariant();

        switch (upper.Length)
        {
            case Length:
                code = new CountryCode(upper);
                return true;

            case Alpha3Length when Alpha2ByAlpha3.TryGetValue(upper, out var alpha2):
                code = new CountryCode(alpha2);
                return true;

            default:
                return false;
        }
    }

    public override string ToString() => Value;

    private static FrozenDictionary<string, string> BuildRegionTable()
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            RegionInfo region;

            try
            {
                region = new RegionInfo(culture.Name);
            }
            catch (ArgumentException)
            {
                continue;
            }

            var alpha3 = region.ThreeLetterISORegionName.ToUpperInvariant();
            var alpha2 = region.TwoLetterISORegionName.ToUpperInvariant();

            if (alpha3.Length != Alpha3Length
                || alpha2.Length != Length
                || !alpha3.All(char.IsAsciiLetter)
                || !alpha2.All(char.IsAsciiLetter))
            {
                continue;
            }

            table.TryAdd(alpha3, alpha2);
        }

        return table.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
