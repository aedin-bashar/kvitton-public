namespace Kvitton.Application.Common;

public interface IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken = default);

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
