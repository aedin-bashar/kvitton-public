using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Privacy;

public sealed record EraseMyAccount(Guid UserId) : IRequest<Result<AccountErasureReport>>;

public sealed record AccountErasureReport(string Email, int ReceiptsErased, int ImagesErased);
