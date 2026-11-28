using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Npgsql;
using PubBackend.Data;

namespace PubBackend.Tests.Infrastructure;

// The tests run against a real Postgres, citext, xmin and the SQL of the migrations are part of what is tested.
// The database is "pub_test" on the server of the app's own connection string (its user-secrets),
// or the one in the PUB_TEST_CONNECTION environment variable. It is dropped and migrated once per test run.
public static class TestDatabase
{
    private static readonly Lazy<Task> Ready = new(CreateAsync);

    public static string ConnectionString { get; } = Build();

    public static Task EnsureReadyAsync() => Ready.Value;

    // waits for the drop and migrate first, or a test touching the database before any app started
    // would have its rows wiped by it
    public static PubDbContext CreateContext(params IInterceptor[] interceptors)
    {
        EnsureReadyAsync().GetAwaiter().GetResult();
        return Raw(interceptors);
    }

    private static PubDbContext Raw(params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<PubDbContext>()
            .UseNpgsql(ConnectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(interceptors)
            .Options);

    private static string Build()
    {
        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly)
            .AddEnvironmentVariables()
            .Build();

        var connection = config["PUB_TEST_CONNECTION"] ?? config.GetConnectionString("Default")
            ?? throw new InvalidOperationException(
                "Set ConnectionStrings:Default in PubBackend's user-secrets or PUB_TEST_CONNECTION.");

        return new NpgsqlConnectionStringBuilder(connection) { Database = "pub_test" }.ConnectionString;
    }

    private static async Task CreateAsync()
    {
        await using var db = Raw();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }
}
