namespace Kvitton.Application.Retention;

public interface IExpiredDataCleaner
{
    public Task<ExpiredDataPurge> PurgeAsync(
        DateTimeOffset nowUtc,
        DateTimeOffset receiptsSoftDeletedBeforeUtc,
        CancellationToken cancellationToken = default);
}

public sealed record ExpiredDataPurge(int ReceiptsErased, int RefreshTokensErased);
