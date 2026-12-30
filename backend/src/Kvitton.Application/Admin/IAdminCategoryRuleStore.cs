using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public interface IAdminCategoryRuleStore
{
    public Task<CategoryRule?> FindSystemAsync(
        CategoryRuleId ruleId,
        CancellationToken cancellationToken = default);

    public void Add(CategoryRule rule);

    public void Remove(CategoryRule rule);
}
