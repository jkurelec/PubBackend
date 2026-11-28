using PubBackend.Auth;

namespace PubBackend.Services;

// removes expired refresh tokens at startup and every few hours after
public sealed class SessionCleanupService(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<SessionCleanupService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);

        // ends with an OperationCanceledException when the app stops
        for (;;)
        {
            await RunOnceAsync(stoppingToken);
            await timer.WaitForNextTickAsync(stoppingToken);
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var removed = await scope.ServiceProvider.GetRequiredService<SessionService>().DeleteExpiredAsync(ct);

            if (removed > 0)
                logger.LogInformation("Removed {Count} expired sessions", removed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // a failed run is retried at the next tick, it must not stop the app
            logger.LogError(ex, "Removing expired sessions failed");
        }
    }
}
