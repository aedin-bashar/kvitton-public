using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Application.Identity;

namespace Kvitton.Application.Profile;

internal sealed class GetProfileHandler
    : IRequestHandler<GetProfile, Result<ProfileView>>
{
    private readonly IUserProfileStore _profiles;
    private readonly IIdentityService _identity;

    public GetProfileHandler(IUserProfileStore profiles, IIdentityService identity)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(identity);

        _profiles = profiles;
        _identity = identity;
    }

    public async Task<Result<ProfileView>> HandleAsync(
        GetProfile request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var account = await _identity
            .GetAccountAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (account is null)
        {
            return ProfileErrors.AccountNotFound;
        }

        var profile = await _profiles
            .GetOrCreateAsync(request.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (profile is null)
        {
            return ProfileErrors.AccountNotFound;
        }

        return ProfileMapper.ToView(profile, account.EmailVerified);
    }
}
