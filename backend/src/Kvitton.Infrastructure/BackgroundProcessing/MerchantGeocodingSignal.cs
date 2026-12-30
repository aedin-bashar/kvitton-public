namespace Kvitton.Infrastructure.BackgroundProcessing;

/// <summary>Wakes the geocoding worker early. Requests made while one is waiting are merged.</summary>
public sealed class MerchantGeocodingSignal : IDisposable
{
    private readonly SemaphoreSlim _requested = new(0, 1);

    public void Request()
    {
        try
        {
            _requested.Release();
        }
        catch (SemaphoreFullException)
        {
            // A pass is already requested and will see every merchant saved so far.
        }
    }

    public Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _requested.WaitAsync(timeout, cancellationToken);

    public void Dispose() => _requested.Dispose();
}
