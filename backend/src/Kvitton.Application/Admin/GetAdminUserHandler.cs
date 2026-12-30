using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Quotas;

namespace Kvitton.Application.Admin;

internal sealed class GetAdminUserHandler : IRequestHandler<GetAdminUser, Result<AdminUserDetail>>
{
    private readonly IAdminUserReadModel _users;
    private readonly IQuotaPeriodCalculator _calendar;
    private readonly IClock _clock;

    public GetAdminUserHandler(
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

    public async Task<Result<AdminUserDetail>> HandleAsync(
        GetAdminUser request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var nowUtc = _clock.UtcNow;

        var user = await _users
            .FindAsync(request.UserId, _calendar.PeriodKeyAt(nowUtc), nowUtc, cancellationToken)
            .ConfigureAwait(false);

        return user is null
            ? AdminErrors.UserNotFound
            : user;
    }
}
