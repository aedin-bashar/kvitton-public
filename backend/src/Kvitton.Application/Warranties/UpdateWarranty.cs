using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Warranties;

public sealed record UpdateWarranty(
    Guid UserId,
    WarrantyTrackingId Id,
    string ProductName,
    int WarrantyMonths,
    string? Note) : IRequest<Result<WarrantyView>>;
