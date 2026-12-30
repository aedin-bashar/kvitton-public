using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Profile;

public sealed record GetProfile(Guid UserId) : IRequest<Result<ProfileView>>;
