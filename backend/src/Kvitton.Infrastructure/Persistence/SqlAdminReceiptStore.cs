using Kvitton.Application.Admin;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminReceiptStore : IAdminReceiptStore
{
    private readonly KvittonDbContext _context;

    public SqlAdminReceiptStore(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public Task<Receipt?> FindAsync(
        ReceiptId receiptId,
        CancellationToken cancellationToken = default) =>
        _context.Receipts
            .SingleOrDefaultAsync(receipt => receipt.Id == receiptId, cancellationToken);
}
