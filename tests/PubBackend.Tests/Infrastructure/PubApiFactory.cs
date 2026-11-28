using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using PubBackend.Auth;
using PubBackend.Geocoding;

namespace PubBackend.Tests.Infrastructure;

// The whole app in memory, on the test database, with a clock the tests move and a fake Google.
public sealed class PubApiFactory : WebApplicationFactory<Program>
{
    public string Environment { get; init; } = "Development";

    // empty to check that the app refuses to start without it
    public string ContactEmail { get; init; } = "tests@example.com";

    public const string SigningKey = "dGVzdC1zaWduaW5nLWtleS10aGF0LWlzLWxvbmctZW5vdWdoLWZvci1obWFjLXNoYTI1Ng==";

    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);
    public FakeGoogle Google { get; } = new();
    public FakeGeocoder Geocoder { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        TestDatabase.EnsureReadyAsync().GetAwaiter().GetResult();

        builder.UseEnvironment(Environment);

        // added last, so it wins over appsettings and the developer's user-secrets
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = TestDatabase.ConnectionString,
            ["Auth:SigningKey"] = SigningKey,
            ["Geocoding:ContactEmail"] = ContactEmail
        }));

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<IGoogleTokenValidator>(Google);
            services.RemoveAll<IGeocoder>();
            services.AddSingleton<IGeocoder>(Geocoder);

            // the cleanup job would race the tests for expired sessions; its tests start it themselves
            services.RemoveAll<IHostedService>();
        });
    }

    // a browser that keeps its cookies
    public ApiClient Client(ClientApp? app = ClientApp.Attendee) => Create(app, handleCookies: true);

    // sends only the Cookie header the test sets
    public ApiClient RawClient(ClientApp? app = ClientApp.Attendee, string? cookie = null)
    {
        var client = Create(app, handleCookies: false);
        client.Cookie = cookie;
        return client;
    }

    private ApiClient Create(ClientApp? app, bool handleCookies) =>
        new(CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = handleCookies
        }), app);

    public T Service<T>() where T : notnull => Services.GetRequiredService<T>();
}
