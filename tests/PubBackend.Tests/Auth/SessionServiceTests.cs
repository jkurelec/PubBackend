using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using PubBackend.Auth;
using PubBackend.Data.Entities;
using PubBackend.Services;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Auth;

public class SessionServiceTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    // just before the rotation is saved, another request rotates the same row (simulated by touching it)
    private sealed class ConcurrentRefresh(long sessionId) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            await using var connection = new NpgsqlConnection(TestDatabase.ConnectionString);
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("UPDATE user_session SET created_at = created_at WHERE id = @id", connection);
            command.Parameters.AddWithValue("id", sessionId);
            await command.ExecuteNonQueryAsync(ct);
            return result;
        }
    }

    [Fact]
    public async Task Losing_a_concurrent_rotation_returns_only_an_access_token()
    {
        var user = await TestUsers.InsertAsync();
        var options = api.Service<IOptions<AuthOptions>>();
        var time = TimeProvider.System;

        IssuedRefreshToken issued;
        await using (var db = TestDatabase.CreateContext())
            issued = await new SessionService(db, options, time).StartAsync(user, ClientApp.Attendee, default);

        long sessionId;
        await using (var db = TestDatabase.CreateContext())
            sessionId = await db.UserSessions.Where(x => x.FamilyId == issued.FamilyId).Select(x => x.Id).SingleAsync();

        await using (var db = TestDatabase.CreateContext(new ConcurrentRefresh(sessionId)))
        {
            var result = await new SessionService(db, options, time).RefreshAsync(issued.Token, ClientApp.Attendee, default);

            Assert.Null(result.NewToken);
            Assert.Equal(user.Id, result.User.Id);
            Assert.Equal(issued.FamilyId, result.FamilyId);
        }

        // nothing of the losing rotation was saved
        await using (var db = TestDatabase.CreateContext())
        {
            Assert.Equal(1, await db.UserSessions.CountAsync(x => x.FamilyId == issued.FamilyId));
            Assert.Null((await db.UserSessions.SingleAsync(x => x.Id == sessionId)).RevokedAt);
        }
    }

    [Fact]
    public async Task Cleanup_removes_expired_sessions_and_logs_it()
    {
        var user = await TestUsers.InsertAsync();
        await using (var db = TestDatabase.CreateContext())
        {
            db.UserSessions.Add(new UserSession
            {
                UserId = user.Id, App = ClientApp.Attendee, FamilyId = Guid.NewGuid(),
                TokenHash = Guid.NewGuid().ToByteArray().Concat(Guid.NewGuid().ToByteArray()).ToArray(),
                CreatedAt = DateTime.UtcNow.AddDays(-40), ExpiresAt = DateTime.UtcNow.AddDays(-10)
            });
            await db.SaveChangesAsync();
        }

        var logger = new ListLogger<SessionCleanupService>();
        var cleanup = new SessionCleanupService(api.Service<IServiceScopeFactory>(), TimeProvider.System, logger);
        await using (var db = TestDatabase.CreateContext())
            Assert.Equal(1, await db.UserSessions.CountAsync(x => x.UserId == user.Id));

        await cleanup.RunOnceAsync(default);
        await using (var db = TestDatabase.CreateContext())
            Assert.Equal(0, await db.UserSessions.CountAsync(x => x.UserId == user.Id));
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Information && e.Message.StartsWith("Removed "));

        // nothing left to remove: nothing logged
        logger.Entries.Clear();
        await cleanup.RunOnceAsync(default);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task Cleanup_logs_failures_and_goes_on()
    {
        var services = new ServiceCollection()
            .AddScoped<SessionService>(_ => throw new InvalidOperationException("database down"))
            .BuildServiceProvider();
        var logger = new ListLogger<SessionCleanupService>();

        await new SessionCleanupService(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, logger)
            .RunOnceAsync(default);

        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Error && e.Exception is InvalidOperationException);
    }

    [Fact]
    public async Task Cleanup_stops_when_the_app_stops()
    {
        var cleanup = new SessionCleanupService(api.Service<IServiceScopeFactory>(), TimeProvider.System,
            new ListLogger<SessionCleanupService>());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cleanup.RunOnceAsync(new CancellationToken(true)));
    }

    [Fact]
    public async Task Cleanup_runs_at_start_and_every_interval()
    {
        await using var own = new PubApiFactory();
        var logger = new ListLogger<SessionCleanupService>();
        var cleanup = new SessionCleanupService(own.Service<IServiceScopeFactory>(), own.Time, logger);
        var user = await TestUsers.InsertAsync();
        var now = own.Time.GetUtcNow().UtcDateTime;
        UserSession Session(DateTime expiresAt) => new()
        {
            UserId = user.Id, App = ClientApp.Attendee, FamilyId = Guid.NewGuid(),
            TokenHash = Guid.NewGuid().ToByteArray().Concat(Guid.NewGuid().ToByteArray()).ToArray(),
            CreatedAt = now.AddDays(-1), ExpiresAt = expiresAt
        };

        // an expired session for the run at start, so the test can see that run has finished
        await using (var db = TestDatabase.CreateContext())
        {
            db.UserSessions.Add(Session(now.AddMinutes(-1)));
            await db.SaveChangesAsync();
        }

        await cleanup.StartAsync(default);
        for (var i = 0; i < 100 && !logger.Entries.Any(e => e.Message.StartsWith("Removed ")); i++)
            await Task.Delay(50);

        // a session that expires after that run, so only the run one interval later can remove it
        var session = Session(now.AddMinutes(1));
        await using (var db = TestDatabase.CreateContext())
        {
            db.UserSessions.Add(session);
            await db.SaveChangesAsync();
        }

        own.Time.Advance(SessionCleanupService.Interval);
        var removed = false;
        for (var i = 0; i < 100 && !removed; i++)
        {
            await Task.Delay(50);
            await using var db = TestDatabase.CreateContext();
            removed = !await db.UserSessions.AnyAsync(x => x.Id == session.Id);
        }

        await cleanup.StopAsync(default);
        Assert.True(removed);
        Assert.Contains(logger.Entries, e => e.Message.StartsWith("Removed "));
    }
}

public sealed class ListLogger<T> : ILogger<T>
{
    public sealed record Entry(LogLevel Level, string Message, Exception? Exception);

    public List<Entry> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        lock (Entries)
            Entries.Add(new Entry(logLevel, formatter(state, exception), exception));
    }
}
