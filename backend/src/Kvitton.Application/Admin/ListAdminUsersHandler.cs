using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;

namespace Kvitton.Application.Admin;

internal sealed class ListAdminUsersHandler : IRequestHandler<ListAdminUsers, Result<AdminUserPage>>
{
    private readonly IAdminUserReadModel _users;
    private readonly IQuotaPeriodCalculator _calendar;
    private readonly IClock _clock;

    public ListAdminUsersHandler(
        IAdminUserReadModel users,
        IQuotaPeriodCalculator calendar,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(clock);

        _users = users;
        _calendar = calendar;
        _clock = clock;
    }

    public async Task<Result<AdminUserPage>> HandleAsync(
        ListAdminUsers request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = _clock.UtcNow;

        var page = await _users
            .ListAsync(
                new AdminUserListCriteria(
                    request.Search,
                    request.Verified,
                    request.LockedOut,
                    request.Role,
                    request.Sort,
                    _calendar.PeriodKeyAt(nowUtc),
                    nowUtc,
                    request.Skip,
                    request.PageSize),
                cancellationToken)
            .ConfigureAwait(false);

        return page;
    }
}
