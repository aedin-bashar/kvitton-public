using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Admin;

public interface IAdminReceiptStore
{
    public Task<Receipt?> FindAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default);
}
