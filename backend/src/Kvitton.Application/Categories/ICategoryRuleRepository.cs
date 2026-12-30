using Kvitton.Domain.Categories;

namespace Kvitton.Application.Categories;

public interface ICategoryRuleRepository
{
    public Task<IReadOnlyList<CategoryRule>> FindUserRulesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<CategoryRule>> FindSystemRulesAsync(
        CancellationToken cancellationToken = default);

    public Task<CategoryRule?> FindUserRuleAsync(
        Guid userId,
        string normalisedMerchantKey,
        CancellationToken cancellationToken = default);

    public void Add(CategoryRule rule);

    public Task<CategoryRule?> FindOwnedAsync(
        CategoryRuleId id,
        Guid userId,
        CancellationToken cancellationToken = default);

    public void Remove(CategoryRule rule);
}
