using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Warranties;

public sealed record ListWarranties(Guid UserId) : IRequest<Result<IReadOnlyList<WarrantyView>>>;
