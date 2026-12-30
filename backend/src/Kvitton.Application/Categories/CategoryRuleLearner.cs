using Kvitton.Domain.Categories;

namespace Kvitton.Application.Categories;

internal sealed class CategoryRuleLearner : ICategoryRuleLearner
{
    private readonly ICategoryRuleRepository _rules;

    public CategoryRuleLearner(ICategoryRuleRepository rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        _rules = rules;
    }

    public async Task LearnAsync(
        Guid userId,
        CategoryId categoryId,
        string normalisedMerchantKey,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken = default)
    {
        var existing = await _rules
            .FindUserRuleAsync(userId, normalisedMerchantKey, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            existing.ReassignCategory(categoryId);

            return;
        }

        _rules.Add(CategoryRule.CreateUserRule(
            CategoryRuleId.New(),
            userId,
            categoryId,
            normalisedMerchantKey,
            nowUtc));
    }
}
