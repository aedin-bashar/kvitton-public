using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record UpdateReceiptData(
    Guid UserId,
    ReceiptId Id,
    ReceiptCorrections Corrections) : IRequest<Result>
{
    public const int MaxItems = 500;
}
