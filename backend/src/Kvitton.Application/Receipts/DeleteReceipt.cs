using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Receipts;

public sealed record DeleteReceipt(Guid UserId, ReceiptId Id) : IRequest<Result>;
