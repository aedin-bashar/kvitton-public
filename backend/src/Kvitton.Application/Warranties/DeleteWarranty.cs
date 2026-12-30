using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Warranties;

public sealed record DeleteWarranty(Guid UserId, WarrantyTrackingId Id) : IRequest<Result>;
