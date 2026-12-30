using Kvitton.Application.Admin;
using Kvitton.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminCategoryRuleStore : IAdminCategoryRuleStore
{
    private readonly KvittonDbContext _context;

    public SqlAdminCategoryRuleStore(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public Task<CategoryRule?> FindSystemAsync(
        CategoryRuleId ruleId,
        CancellationToken cancellationToken = default) =>
        _context.CategoryRules
            .SingleOrDefaultAsync(
                rule => rule.Id == ruleId && rule.Scope == CategoryRuleScope.System,
                cancellationToken);

    public void Add(CategoryRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        _context.CategoryRules.Add(rule);
    }

    public void Remove(CategoryRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        _context.CategoryRules.Remove(rule);
    }
}
