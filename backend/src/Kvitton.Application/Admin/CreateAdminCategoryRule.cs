using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public sealed record CreateAdminCategoryRule(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    CategoryId CategoryId,
    CategoryRuleMatchType MatchType,
    string Pattern,
    int Priority) : IRequest<Result<AdminCategoryRuleSummary>>;

public sealed record AdminCategoryRuleSummary(
    Guid Id,
    Guid CategoryId,
    CategoryRuleMatchType MatchType,
    string Pattern,
    int Priority,
    int TimesApplied,
    DateTimeOffset CreatedAtUtc)
{
    internal static AdminCategoryRuleSummary From(CategoryRule rule) => new(
        rule.Id.Value,
        rule.CategoryId.Value,
        rule.MatchType,
        rule.Pattern,
        rule.Priority,
        rule.TimesApplied,
        rule.CreatedAtUtc);
}
