using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests;

public class AppStartupTests
{
    [Fact]
    public async Task Development_serves_the_OpenAPI_document_and_allows_the_frontends()
    {
        await using var api = new PubApiFactory { Environment = "Development" };
        var client = api.Client(app: null);

        await client.Get("/openapi/v1.json").Expect(HttpStatusCode.OK);

        var preflight = new HttpRequestMessage(HttpMethod.Options, "/auth/refresh");
        preflight.Headers.Add("Origin", "https://localhost:7076");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        var response = await client.Http.SendAsync(preflight);

        Assert.Equal("https://localhost:7076", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", response.Headers.GetValues("Access-Control-Allow-Credentials").Single());
    }

    [Fact]
    public async Task Production_hides_the_OpenAPI_document_and_allows_no_other_origins()
    {
        await using var api = new PubApiFactory { Environment = "Production" };
        var user = await api.RegisterAsync();

        // even logged in, there is nothing there
        await user.Client.Get("/openapi/v1.json").Expect(HttpStatusCode.NotFound);
        var client = api.Client(app: null);

        var preflight = new HttpRequestMessage(HttpMethod.Options, "/auth/refresh");
        preflight.Headers.Add("Origin", "https://localhost:7076");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        var response = await client.Http.SendAsync(preflight);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    // the developer's own database must never be touched by the tests
    [Fact]
    public async Task The_app_under_test_uses_the_test_database()
    {
        await using var api = new PubApiFactory();
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PubBackend.Data.PubDbContext>();

        Assert.Equal("pub_test", db.Database.GetDbConnection().Database);
    }

    // Nominatim's usage policy needs a contact, so the app refuses to start without one
    [Fact]
    public async Task The_app_does_not_start_without_a_geocoding_contact()
    {
        await using var api = new PubApiFactory { ContactEmail = "" };

        var ex = Assert.ThrowsAny<Exception>(() => api.Client());
        Assert.Contains("Geocoding:ContactEmail", ex.ToString());
    }

    // the fallback policy: nothing is open unless it says [AllowAnonymous]
    [Fact]
    public async Task Anything_not_marked_anonymous_needs_a_login()
    {
        await using var api = new PubApiFactory();
        await api.Client().Get("/nothing-here").Expect(HttpStatusCode.Unauthorized);
    }
}
