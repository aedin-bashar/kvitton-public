using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Admin;

public sealed record GetAdminSettings : IRequest<Result<AdminSettings>>;
