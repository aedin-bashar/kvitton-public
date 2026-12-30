using Kvitton.Application.Common;
using Kvitton.Application.Common.Messaging;

namespace Kvitton.Application.Returns;

public sealed record ListOpenReturns(Guid UserId)
    : IRequest<Result<IReadOnlyList<OpenReturnView>>>;

public sealed record OpenReturnView(
    Guid ReceiptId,
    string? MerchantName,
    DateOnly PurchaseDate,
    decimal? TotalAmount,
    string? CurrencyCode,
    DateOnly ReturnDeadline,
    int DaysRemaining)
{
    public static OpenReturnView Of(OpenReturnRow row, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(row);

        return new OpenReturnView(
            row.ReceiptId.Value,
            row.MerchantName,
            row.PurchaseDate,
            row.TotalAmount,
            row.CurrencyCode,
            row.ReturnDeadline,
            row.ReturnDeadline.DayNumber - asOf.DayNumber);
    }
}
