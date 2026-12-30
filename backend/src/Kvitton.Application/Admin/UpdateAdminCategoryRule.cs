using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public sealed record UpdateAdminCategoryRule(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    CategoryRuleId RuleId,
    CategoryId CategoryId,
    CategoryRuleMatchType MatchType,
    string Pattern,
    int Priority) : IRequest<Result<AdminCategoryRuleSummary>>;
