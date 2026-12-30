using Kvitton.Application.Admin;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Persistence;

public sealed class SqlAdminMerchantStore : IAdminMerchantStore
{
    private readonly KvittonDbContext _context;

    public SqlAdminMerchantStore(KvittonDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _context = context;
    }

    public Task<Merchant?> FindAsync(
        MerchantId merchantId,
        CancellationToken cancellationToken = default) =>
        _context.Merchants
            .SingleOrDefaultAsync(merchant => merchant.Id == merchantId, cancellationToken);

    public async Task<MerchantMergeCounts> MergeAsync(
        Merchant survivor,
        Merchant duplicate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survivor);
        ArgumentNullException.ThrowIfNull(duplicate);

        var survivorId = survivor.Id;
        var duplicateId = duplicate.Id;
        var survivorKey = survivor.NormalisedKey;
        var duplicateKey = duplicate.NormalisedKey;

        await using var transaction = await _context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        var receiptsRepointed = await _context.Receipts
            .IgnoreQueryFilters()
            .Where(receipt => receipt.MerchantId == duplicateId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(receipt => receipt.MerchantId, (MerchantId?)survivorId),
                cancellationToken)
            .ConfigureAwait(false);

        var rulesRepointed = await _context.CategoryRules
            .Where(rule =>
                rule.Scope == CategoryRuleScope.User
                && rule.Pattern == duplicateKey)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(rule => rule.Pattern, survivorKey),
                cancellationToken)
            .ConfigureAwait(false);

        _context.Merchants.Remove(duplicate);

        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return new MerchantMergeCounts(receiptsRepointed, rulesRepointed);
    }
}
