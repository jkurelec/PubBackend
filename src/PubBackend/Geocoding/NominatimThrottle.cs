namespace PubBackend.Geocoding;

// Nominatim allows one request per second for the whole application, so all calls queue here.
public sealed class NominatimThrottle(TimeProvider time)
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _next = DateTimeOffset.MinValue;

    public async Task<T> RunAsync<T>(Func<Task<T>> call, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var wait = _next - time.GetUtcNow();
            if (wait > TimeSpan.Zero)
                await Task.Delay(wait, time, ct);

            try
            {
                return await call();
            }
            finally
            {
                _next = time.GetUtcNow() + Interval;
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
