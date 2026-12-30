using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Warranties;

public sealed record CreateWarranty(
    Guid UserId,
    ReceiptId ReceiptId,
    Guid? ReceiptItemId,
    string ProductName,
    int WarrantyMonths,
    DateOnly? PurchaseDate,
    string? Note) : IRequest<Result<WarrantyView>>;
