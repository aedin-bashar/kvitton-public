using Kvitton.Application.Admin;
using Kvitton.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminCategoryRuleReadModel : IAdminCategoryRuleReadModel
{
    private readonly KvittonDbContext _context;

    public SqlAdminCategoryRuleReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<AdminCategoryRulePage> ListAsync(
        AdminCategoryRuleListCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var matching = Matching(_context, criteria.CategoryId, criteria.Search);

        var totalCount = await matching.CountAsync(cancellationToken).ConfigureAwait(false);

        var rows = await Page(_context, matching, criteria.Skip, criteria.Take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new AdminCategoryRulePage(rows, totalCount);
    }

    internal static IQueryable<CategoryRule> Matching(
        KvittonDbContext context,
        CategoryId? categoryId,
        string? search)
    {
        ArgumentNullException.ThrowIfNull(context);

        var matching = context.CategoryRules
            .AsNoTracking()
            .Where(rule => rule.Scope == CategoryRuleScope.System);

        if (categoryId is { } wanted)
        {
            matching = matching.Where(rule => rule.CategoryId == wanted);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();

            matching = matching.Where(rule => rule.Pattern.Contains(term));
        }

        return matching;
    }

    internal static IQueryable<AdminCategoryRuleRow> Page(
        KvittonDbContext context,
        IQueryable<CategoryRule> matching,
        int skip,
        int take)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(matching);

        return matching
            .OrderBy(rule => rule.Priority)
            .ThenBy(rule => rule.MatchType)
            .ThenBy(rule => rule.Id)
            .Skip(skip)
            .Take(take)
            .Join(
                context.Categories.AsNoTracking(),
                rule => rule.CategoryId,
                category => category.Id,
                (rule, category) => new AdminCategoryRuleRow(
                    rule.Id,
                    rule.CategoryId,
                    category.NameSv,
                    category.NameEn,
                    rule.MatchType,
                    rule.Pattern,
                    rule.Priority,
                    rule.TimesApplied,
                    rule.CreatedAtUtc));
    }
}
