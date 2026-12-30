namespace Kvitton.Application.Insights;

public interface IHomeLocationReader
{
    public Task<HomeLocationLookup> FindAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
