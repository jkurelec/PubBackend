using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using PubBackend.Common;
using PubBackend.Data.Entities;
using PubBackend.Geocoding;

namespace PubBackend.Tests.Locations;

public class NominatimGeocoderTests
{
    // answers every request with what the test set, and remembers the requests
    private sealed class FakeNominatim : HttpMessageHandler
    {
        public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } =
            (_, _) => Task.FromResult(Json("[]"));

        public List<string> Requests { get; } = [];
        public List<HttpRequestMessage> Messages { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!.PathAndQuery);
            Messages.Add(request);
            return Respond(request, ct);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static GeocodingOptions Options() => new() { ContactEmail = "a@b.c", MaxResults = 10 };

    private static (NominatimGeocoder Geocoder, FakeNominatim Nominatim) Create(TimeProvider? time = null)
    {
        var nominatim = new FakeNominatim();
        var http = new HttpClient(nominatim) { BaseAddress = new Uri("https://nominatim.test/") };
        var geocoder = new NominatimGeocoder(http, new NominatimThrottle(time ?? TimeProvider.System),
            new MemoryCache(new MemoryCacheOptions()), Microsoft.Extensions.Options.Options.Create(Options()));
        return (geocoder, nominatim);
    }

    private const string FullPlace = """
        {
          "osm_type": "node", "osm_id": 123, "lat": "45.8131", "lon": "15.9775", "name": "Pub Kvatrić",
          "address": { "amenity": "Kvatrić", "road": "Ilica", "house_number": "12", "postcode": "10000",
                       "city": "Zagreb", "country": "Hrvatska", "country_code": "HR" }
        }
        """;

    [Fact]
    public async Task Search_asks_without_a_language_so_names_come_in_the_countrys_own_language()
    {
        var (geocoder, nominatim) = Create();
        nominatim.Respond = (_, _) => Task.FromResult(Json($"[{FullPlace}]"));

        var places = await geocoder.SearchAsync("  Pub KVATRIĆ ", null, default);

        Assert.Equal(new GeocodedPlace("Pub Kvatrić", "Ilica 12", "10000", "Zagreb", "Hrvatska", "hr",
            45.8131, 15.9775, OsmType.Node, 123), places.Single());
        Assert.Equal("/search?format=jsonv2&addressdetails=1&limit=10&q=pub%20kvatri%C4%87",
            nominatim.Requests.Single());
        Assert.Empty(nominatim.Messages.Single().Headers.AcceptLanguage);
    }

    [Fact]
    public async Task Search_near_a_point_prefers_a_box_around_it()
    {
        var (geocoder, nominatim) = Create();

        await geocoder.SearchAsync("pub", new Coordinates(45.81312, 15.97754), default);

        Assert.EndsWith("&viewbox=15.48,46.31,16.48,45.31", nominatim.Requests.Single());
    }

    public static TheoryData<string, string?, string?, string?, OsmType?, long?> Places => new()
    {
        // empty name: the amenity; road without number
        { """{"osm_type":"way","osm_id":7,"lat":"1","lon":"2","name":"","address":{"amenity":"Bar","road":"Ilica","town":"Samobor"}}""",
            "Bar", "Ilica", "Samobor", OsmType.Way, 7 },
        // no name at all, no road, a village
        { """{"osm_type":"relation","osm_id":8,"lat":"1","lon":"2","address":{"village":"Selo","house_number":"3"}}""",
            null, null, "Selo", OsmType.Relation, 8 },
        // no address object, an unknown OSM type
        { """{"osm_type":"other","osm_id":9,"lat":"1","lon":"2","name":"X"}""",
            "X", null, null, null, null },
        // no city, town or village
        { """{"osm_type":"node","osm_id":10,"lat":"1","lon":"2","name":"Y","address":{"country":"Hrvatska"}}""",
            "Y", null, null, OsmType.Node, 10 }
    };

    [Theory]
    [MemberData(nameof(Places))]
    public void Map_copes_with_missing_parts(string json, string? name, string? address, string? city, OsmType? type, long? id)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        var place = NominatimGeocoder.Map(document.RootElement);

        Assert.Equal((name, address, city, type, id), (place.Name, place.Address, place.City, place.OsmType, place.OsmId));
        Assert.Null(place.CountryCode);
        Assert.Equal((1d, 2d), (place.Lat, place.Lon));
    }

    [Fact]
    public async Task Reverse_rounds_the_point_and_maps_the_place()
    {
        var (geocoder, nominatim) = Create();
        nominatim.Respond = (_, _) => Task.FromResult(Json(FullPlace));

        var place = await geocoder.ReverseAsync(new Coordinates(45.81312345678, 15.977549), default);

        Assert.Equal("Pub Kvatrić", place!.Name);
        Assert.Equal("/reverse?format=jsonv2&addressdetails=1&zoom=18&lat=45.813123&lon=15.977549",
            nominatim.Requests.Single());
    }

    [Fact]
    public async Task Reverse_where_there_is_no_address_is_null()
    {
        var (geocoder, nominatim) = Create();
        nominatim.Respond = (_, _) => Task.FromResult(Json("""{"error":"Unable to geocode"}"""));

        Assert.Null(await geocoder.ReverseAsync(new Coordinates(43, 16), default));
    }

    [Fact]
    public async Task Answers_are_cached()
    {
        var (geocoder, nominatim) = Create();
        nominatim.Respond = (request, _) => Task.FromResult(request.RequestUri!.AbsolutePath == "/search"
            ? Json("[]")
            : Json("""{"error":"Unable to geocode"}"""));

        await geocoder.SearchAsync("pub", null, default);
        await geocoder.SearchAsync("PUB ", null, default);
        await geocoder.ReverseAsync(new Coordinates(43, 16), default);
        await geocoder.ReverseAsync(new Coordinates(43.0000001, 16), default);

        Assert.Equal(2, nominatim.Requests.Count);
    }

    public static TheoryData<string> Failures => ["status 500", "connection refused", "not json", "timeout"];

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Failures_become_503(string failure)
    {
        var (geocoder, nominatim) = Create();
        nominatim.Respond = (_, _) => failure switch
        {
            "status 500" => Task.FromResult(Json("oops", HttpStatusCode.InternalServerError)),
            "connection refused" => throw new HttpRequestException("refused"),
            "not json" => Task.FromResult(Json("<html>")),
            _ => throw new TaskCanceledException("the HttpClient timeout")
        };

        var ex = await Assert.ThrowsAsync<ServiceUnavailableException>(() => geocoder.SearchAsync("pub", null, default));
        Assert.Equal("geocoding_unavailable", ex.Code);
    }

    [Fact]
    public async Task A_caller_that_gives_up_is_not_a_failure()
    {
        var (geocoder, nominatim) = Create();
        using var cts = new CancellationTokenSource();
        nominatim.Respond = (_, _) =>
        {
            cts.Cancel();
            throw new TaskCanceledException("caller gave up");
        };

        await Assert.ThrowsAsync<TaskCanceledException>(() => geocoder.SearchAsync("pub", null, cts.Token));
    }

    [Fact]
    public void The_client_identifies_the_application()
    {
        var services = new ServiceCollection()
            .AddSingleton(Microsoft.Extensions.Options.Options.Create(new GeocodingOptions
            {
                BaseUrl = "https://nominatim.example/", ContactEmail = "pub@example.com"
            }))
            .BuildServiceProvider();
        var http = new HttpClient();

        NominatimGeocoder.ConfigureClient(services, http);

        Assert.Equal(new Uri("https://nominatim.example/"), http.BaseAddress);
        Assert.Equal(NominatimGeocoder.Timeout, http.Timeout);
        Assert.Equal("PubBackend/1.0 (pub@example.com)", http.DefaultRequestHeaders.UserAgent.ToString());
        Assert.Empty(http.DefaultRequestHeaders.AcceptLanguage);
    }

    [Fact]
    public async Task Requests_are_at_least_a_second_apart()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var throttle = new NominatimThrottle(time);
        var calls = 0;

        await throttle.RunAsync(() => Task.FromResult(++calls), default);
        var second = throttle.RunAsync(() => Task.FromResult(++calls), default);

        await Task.Delay(50);
        Assert.Equal(1, calls);
        Assert.False(second.IsCompleted);

        time.Advance(NominatimThrottle.Interval);
        Assert.Equal(2, await second);
    }

    [Fact]
    public async Task A_failed_request_still_counts_for_the_limit()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var throttle = new NominatimThrottle(time);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            throttle.RunAsync<int>(() => throw new InvalidOperationException(), default));
        var next = throttle.RunAsync(() => Task.FromResult(1), default);

        await Task.Delay(50);
        Assert.False(next.IsCompleted);
        time.Advance(NominatimThrottle.Interval);
        Assert.Equal(1, await next);
    }

    [Fact]
    public async Task After_a_quiet_second_there_is_no_wait()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var throttle = new NominatimThrottle(time);

        await throttle.RunAsync(() => Task.FromResult(1), default);
        time.Advance(TimeSpan.FromSeconds(2));

        Assert.True(throttle.RunAsync(() => Task.FromResult(2), default).IsCompleted);
    }
}
