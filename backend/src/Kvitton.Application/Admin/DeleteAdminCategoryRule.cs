using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public sealed record DeleteAdminCategoryRule(
    Guid AdminUserId,
    string AdminEmail,
    string? IpAddress,
    CategoryRuleId RuleId) : IRequest<Result>;
