using Kvitton.Application.Categories;
using Kvitton.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlCategoryRuleRepository : ICategoryRuleRepository
{
    private readonly KvittonDbContext _context;

    public SqlCategoryRuleRepository(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<CategoryRule>> FindUserRulesAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await _context.CategoryRules
            .Where(rule => rule.Scope == CategoryRuleScope.User && rule.UserId == userId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<CategoryRule>> FindSystemRulesAsync(
        CancellationToken cancellationToken = default) =>
        await _context.CategoryRules
            .Where(rule => rule.Scope == CategoryRuleScope.System)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<CategoryRule?> FindUserRuleAsync(
        Guid userId,
        string normalisedMerchantKey,
        CancellationToken cancellationToken = default) =>
        await _context.CategoryRules
            .Where(rule => rule.Scope == CategoryRuleScope.User
                && rule.UserId == userId
                && rule.MatchType == CategoryRuleMatchType.MerchantExact
                && rule.Pattern == normalisedMerchantKey)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(CategoryRule rule) => _context.CategoryRules.Add(rule);

    public async Task<CategoryRule?> FindOwnedAsync(
        CategoryRuleId id,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await _context.CategoryRules

            .Where(rule =>
                rule.Id == id
                && rule.Scope == CategoryRuleScope.User
                && rule.UserId == userId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Remove(CategoryRule rule) => _context.CategoryRules.Remove(rule);
}
