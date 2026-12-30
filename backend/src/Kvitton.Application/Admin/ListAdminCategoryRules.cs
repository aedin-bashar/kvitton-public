using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Admin;

public sealed record ListAdminCategoryRules(
    CategoryId? CategoryId,
    string? Search,
    int Page,
    int PageSize)
    : IRequest<Result<AdminCategoryRulePage>>
{
    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    public int Skip => (int)Math.Min((long)(Page - 1) * PageSize, int.MaxValue);
}
