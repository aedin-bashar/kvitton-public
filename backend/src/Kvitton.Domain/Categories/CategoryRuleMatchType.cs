namespace Kvitton.Domain.Categories;

public enum CategoryRuleMatchType : byte
{
    MerchantExact = 0,

    MerchantContains = 1,

    ItemContains = 2,

    Regex = 3,
}
