using Kvitton.Application.Common;
using Kvitton.Application.Geocoding;
using Kvitton.Application.Merchants;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Tests.Merchants;

internal sealed class FakeMerchantRepository : IMerchantRepository
{
    public List<Merchant> Added { get; } = [];

    public List<string> LookedUp { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public Merchant Existing(string name, DateTimeOffset createdAtUtc)
    {
        var merchant = Merchant.FirstSeen(MerchantName.From(name), createdAtUtc);

        Added.Add(merchant);

        return merchant;
    }

    public Task<Merchant?> FindByKeyAsync(
        string normalisedKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(normalisedKey);

        LastToken = cancellationToken;
        LookedUp.Add(normalisedKey);

        var merchant = Added.FirstOrDefault(
            candidate => string.Equals(
                candidate.NormalisedKey,
                normalisedKey,
                StringComparison.Ordinal));

        return Task.FromResult(merchant);
    }

    public List<IReadOnlyCollection<MerchantId>> ListedIds { get; } = [];

    public Task<IReadOnlyList<Merchant>> ListByIdsAsync(
        IReadOnlyCollection<MerchantId> ids,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        ListedIds.Add(ids);
        LastToken = cancellationToken;

        IReadOnlyList<Merchant> found = [.. Added.Where(merchant => ids.Contains(merchant.Id))];

        return Task.FromResult(found);
    }

    public void Add(Merchant merchant)
    {
        ArgumentNullException.ThrowIfNull(merchant);

        Added.Add(merchant);
    }

    public List<int> PendingGeocodingReads { get; } = [];

    public CancellationToken LastPendingGeocodingToken { get; private set; }

    public Task<IReadOnlyList<Merchant>> FindPendingGeocodingAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        PendingGeocodingReads.Add(batchSize);
        LastPendingGeocodingToken = cancellationToken;

        IReadOnlyList<Merchant> pending = Added
            .Where(merchant =>
                merchant.GeocodeStatus is MerchantGeocodeStatus.NotAttempted
                    or MerchantGeocodeStatus.Failed)
            .Where(merchant =>
                merchant.Address is not null
                || merchant.PostalCode is not null
                || merchant.City is not null)
            .OrderBy(merchant => merchant.CreatedAtUtc)
            .Take(batchSize)
            .ToList();

        return Task.FromResult(pending);
    }
}

internal sealed class StubGeocoder : IGeocoder
{
    private readonly Queue<GeocodeResult> _answers;
    private readonly GeocodeResult _fallback;

    private StubGeocoder(GeocodeResult fallback, IEnumerable<GeocodeResult> answers)
    {
        _fallback = fallback;
        _answers = new Queue<GeocodeResult>(answers);
    }

    public List<GeocodeQuery> Requests { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public static StubGeocoder Always(GeocodeResult result) => new(result, []);

    public static StubGeocoder Answering(params GeocodeResult[] answers) =>
        new(GeocodeResult.Failed("StubGeocoder ran out of queued answers"), answers);

    public Task<GeocodeResult> GeocodeAsync(
        GeocodeQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        Requests.Add(query);
        LastToken = cancellationToken;

        return Task.FromResult(_answers.Count > 0 ? _answers.Dequeue() : _fallback);
    }
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public CancellationToken LastToken { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        LastToken = cancellationToken;

        return Task.CompletedTask;
    }
}

internal sealed class FakeClock : IClock
{
    public FakeClock(DateTimeOffset now) => UtcNow = now;

    public DateTimeOffset UtcNow { get; set; }
}
