using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record GetAdminUser(Guid UserId) : IRequest<Result<AdminUserDetail>>;
