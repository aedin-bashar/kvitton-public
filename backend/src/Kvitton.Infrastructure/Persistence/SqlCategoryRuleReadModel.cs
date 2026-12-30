using Kvitton.Application.Categories;
using Kvitton.Domain.Categories;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlCategoryRuleReadModel : ICategoryRuleReadModel
{
    private readonly KvittonDbContext _context;

    public SqlCategoryRuleReadModel(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public async Task<IReadOnlyList<LearnedRuleRow>> ListLearnedAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await (
            from rule in _context.CategoryRules.AsNoTracking()
            where rule.Scope == CategoryRuleScope.User && rule.UserId == userId
            join category in _context.Categories on rule.CategoryId equals category.Id
            from merchant in _context.Merchants
                .Where(m => m.NormalisedKey == rule.Pattern)
                .DefaultIfEmpty()
            orderby rule.CreatedAtUtc descending
            select new LearnedRuleRow(
                rule.Id.Value,
                merchant.CanonicalName,
                rule.Pattern,
                category.Id.Value,
                category.NameSv,
                category.NameEn,
                category.ColorHex,
                category.IconName,
                rule.TimesApplied,
                rule.CreatedAtUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
