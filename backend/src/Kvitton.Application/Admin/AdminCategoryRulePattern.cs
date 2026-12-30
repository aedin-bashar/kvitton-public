using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

internal static class AdminCategoryRulePattern
{
    public static bool TryNormalise(
        CategoryRuleMatchType matchType,
        string pattern,
        out string? normalised)
    {
        if (matchType is CategoryRuleMatchType.Regex)
        {
            normalised = pattern.Trim();

            return normalised.Length > 0;
        }

        if (MerchantName.TryFrom(pattern, out var name))
        {
            normalised = name.NormalisedKey;

            return true;
        }

        normalised = null;

        return false;
    }
}
