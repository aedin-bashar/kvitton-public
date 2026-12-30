using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record ListAdminMerchants(
    AdminMerchantFilter Filter,
    string? Search,
    int Page,
    int PageSize)
    : IRequest<Result<AdminMerchantPage>>
{
    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    public int Skip => (int)Math.Min((long)(Page - 1) * PageSize, int.MaxValue);
}
