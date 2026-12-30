using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Categories;

internal sealed class CategoryClassifier : ICategoryClassifier
{
    private readonly ICategoryRuleRepository _rules;

    public CategoryClassifier(ICategoryRuleRepository rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        _rules = rules;
    }

    public async Task ClassifyAsync(
        Receipt receipt,
        Merchant? merchant,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(receipt);

        if (receipt.CategoryProtectedByUser
            || (receipt.Status != ReceiptStatus.Processing && !receipt.CanRefreshCategory))
        {
            return;
        }

        var userRules = await _rules
            .FindUserRulesAsync(receipt.UserId, cancellationToken)
            .ConfigureAwait(false);

        var systemRules = await _rules
            .FindSystemRulesAsync(cancellationToken)
            .ConfigureAwait(false);

        var decision = receipt.Status == ReceiptStatus.Processing
            ? receipt.Categorize(userRules, systemRules, merchant?.DefaultCategoryId, nowUtc)
            : receipt.RefreshAutomaticCategory(userRules, systemRules, merchant?.DefaultCategoryId, nowUtc)!.Value;

        if (!decision.FromUserRule && decision.CategoryId != Category.FallbackId
            && systemRules.Any(rule => decision.AppliedRuleIds.Contains(rule.Id)
                && rule.MatchType is CategoryRuleMatchType.MerchantExact or CategoryRuleMatchType.MerchantContains))
        {
            merchant?.SetDefaultCategory(decision.CategoryId);
        }

        if (decision.AppliedRuleIds.Count > 0)
        {
            var candidates = userRules.Concat(systemRules).ToDictionary(rule => rule.Id);

            foreach (var ruleId in decision.AppliedRuleIds)
            {
                candidates[ruleId].RecordApplication();
            }
        }
    }
}
