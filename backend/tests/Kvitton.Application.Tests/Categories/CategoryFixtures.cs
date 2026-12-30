using Kvitton.Application.Categories;
using Kvitton.Application.Common;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Tests.Categories;

internal sealed class FakeCategoryRuleRepository : ICategoryRuleRepository
{
    public List<CategoryRule> UserRules { get; } = [];

    public List<CategoryRule> SystemRules { get; } = [];

    public List<Guid> UserRulesAskedFor { get; } = [];

    public int SystemRulesCalls { get; private set; }

    public List<CategoryRule> Added { get; } = [];

    public Task<IReadOnlyList<CategoryRule>> FindUserRulesAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        UserRulesAskedFor.Add(userId);

        return Task.FromResult<IReadOnlyList<CategoryRule>>([.. UserRules]);
    }

    public Task<IReadOnlyList<CategoryRule>> FindSystemRulesAsync(
        CancellationToken cancellationToken = default)
    {
        SystemRulesCalls++;

        return Task.FromResult<IReadOnlyList<CategoryRule>>([.. SystemRules]);
    }

    public Task<CategoryRule?> FindUserRuleAsync(
        Guid userId,
        string normalisedMerchantKey,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(UserRules.Concat(Added).FirstOrDefault(rule =>
            rule.UserId == userId
            && rule.MatchType == CategoryRuleMatchType.MerchantExact
            && rule.Pattern == normalisedMerchantKey));

    public void Add(CategoryRule rule) => Added.Add(rule);

    public List<CategoryRule> Removed { get; } = [];

    public Task<CategoryRule?> FindOwnedAsync(
        CategoryRuleId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(UserRules.Concat(Added).FirstOrDefault(rule =>
            rule.Id == id
            && rule.Scope == CategoryRuleScope.User
            && rule.UserId == userId));

    public void Remove(CategoryRule rule) => Removed.Add(rule);
}

internal sealed class FakeCategoryRepository : ICategoryRepository
{
    public List<Category> Categories { get; } = [];

    public List<Guid> ListedFor { get; } = [];

    public List<Category> Added { get; } = [];

    public Task<Category?> FindAsync(CategoryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Categories.Concat(Added).FirstOrDefault(category => category.Id == id));

    public Task<Category?> FindOwnedAsync(
        CategoryId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Categories.Concat(Added).FirstOrDefault(category =>
            category.Id == id && !category.IsSystem && category.UserId == userId));

    public Task<IReadOnlyList<Category>> ListForAsync(
        Guid userId,
        bool includeRetired = false,
        CancellationToken cancellationToken = default)
    {
        ListedFor.Add(userId);

        IReadOnlyList<Category> visible =
        [
            .. Categories
                .Concat(Added)
                .Where(category => includeRetired || category.IsActive)
                .Where(category => category.IsSystem || category.UserId == userId)
                .OrderBy(category => category.SortOrder)
                .ThenBy(category => category.NameSv, StringComparer.Ordinal),
        ];

        return Task.FromResult(visible);
    }

    public void Add(Category category) => Added.Add(category);
}

internal sealed class FakeCategoryRuleReadModel : ICategoryRuleReadModel
{
    public Dictionary<Guid, List<LearnedRuleRow>> Rows { get; } = [];

    public List<Guid> Reads { get; } = [];

    public Task<IReadOnlyList<LearnedRuleRow>> ListLearnedAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        Reads.Add(userId);

        return Task.FromResult<IReadOnlyList<LearnedRuleRow>>(
            Rows.TryGetValue(userId, out var rows) ? [.. rows] : []);
    }
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;

        return Task.CompletedTask;
    }
}
