using System.Globalization;
using System.Text.RegularExpressions;

namespace Kvitton.Infrastructure.ReceiptAnalysis;

internal static partial class ReturnTerms
{
    // Only accept a standalone promise. A qualifier can be on a different OCR line.
    public static int? ReadDays(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        int? days = null;
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            if (!OpenPurchase().IsMatch(line))
            {
                if (Restriction().IsMatch(line))
                {
                    return null;
                }

                continue;
            }

            var match = Period().Match(line.Trim().ToString());
            if (!match.Success || days.HasValue)
            {
                return null;
            }

            days = int.Parse(match.Groups["days"].Value, CultureInfo.InvariantCulture);
        }

        return days;
    }

    [GeneratedRegex(@"öppet\s+köp", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpenPurchase();

    [GeneratedRegex(@"^(?:öppet\s+köp(?:\s*:\s*|\s+)(?:gäller\s+)?(?:i\s+)?(?<days>[1-9][0-9]{0,2})\s+dag(?:ar)?|(?<days>[1-9][0-9]{0,2})\s+dagars\s+öppet\s+köp)[.!]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Period();

    [GeneratedRegex(@"\b(?:ej|inte|ingen|inget|inga|endast|utom|förutom|gäller|undant\w*|exkl\w*|villkor\w*|förutsatt|enbart)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Restriction();
}
