using Kvitton.Domain.Warranties;

namespace Kvitton.Application.Warranties;

public sealed record WarrantyView(
    Guid Id,
    Guid ReceiptId,
    Guid? ReceiptItemId,
    string ProductName,
    int WarrantyMonths,
    DateOnly PurchaseDate,
    DateOnly ExpiresOn,
    string? Note,
    int DaysUntilExpiry,
    bool HasExpired)
{
    public static WarrantyView Of(WarrantyTracking warranty, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(warranty);

        return new WarrantyView(
            warranty.Id.Value,
            warranty.ReceiptId.Value,
            warranty.ReceiptItemId,
            warranty.ProductName,
            warranty.WarrantyMonths,
            warranty.PurchaseDate,
            warranty.ExpiresOn,
            warranty.Note,
            warranty.DaysUntilExpiry(asOf),
            warranty.HasExpiredAsOf(asOf));
    }
}
