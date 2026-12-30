using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public interface IAdminCategoryRuleReadModel
{
    public Task<AdminCategoryRulePage> ListAsync(
        AdminCategoryRuleListCriteria criteria,
        CancellationToken cancellationToken = default);
}

public sealed record AdminCategoryRuleListCriteria(
    CategoryId? CategoryId,
    string? Search,
    int Skip,
    int Take);

public sealed record AdminCategoryRulePage(IReadOnlyList<AdminCategoryRuleRow> Rows, int TotalCount);

public sealed record AdminCategoryRuleRow(
    CategoryRuleId Id,
    CategoryId CategoryId,
    string CategoryNameSv,
    string CategoryNameEn,
    CategoryRuleMatchType MatchType,
    string Pattern,
    int Priority,
    int TimesApplied,
    DateTimeOffset CreatedAtUtc);
