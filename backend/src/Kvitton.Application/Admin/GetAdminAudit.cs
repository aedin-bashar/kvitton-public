using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record GetAdminAudit(string? Search, int Page, int PageSize)
    : IRequest<Result<AdminAuditPage>>
{
    public const int DefaultPageSize = 25;

    public const int MaxPageSize = 100;

    public const int MaxSearchLength = 256;

    public int Skip => (int)Math.Min((long)(Page - 1) * PageSize, int.MaxValue);
}
