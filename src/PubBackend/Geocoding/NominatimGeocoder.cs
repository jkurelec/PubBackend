using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using PubBackend.Common;
using PubBackend.Data.Entities;

namespace PubBackend.Geocoding;

// OpenStreetMap's Nominatim (https://nominatim.org/release-docs/latest/api/Overview/).
// Its usage policy: at most 1 request per second, cache results, identify the application.
// No language is requested (no accept-language), so names come in each country's own language:
// Hrvatska and Zagreb, Österreich and Wien. That is also stable, so a country is never saved under two names.
public sealed class NominatimGeocoder(
    HttpClient http, NominatimThrottle throttle, IMemoryCache cache, IOptions<GeocodingOptions> options) : IGeocoder
{
    // half a degree around the point, about 50 km, where results are preferred but not limited to
    private const double ViewboxHalfSize = 0.5;

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    // the typed HttpClient's setup: Nominatim's address and the application's identity
    public static void ConfigureClient(IServiceProvider services, HttpClient http)
    {
        var o = services.GetRequiredService<IOptions<GeocodingOptions>>().Value;
        http.BaseAddress = new Uri(o.BaseUrl);
        http.Timeout = Timeout;
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"PubBackend/1.0 ({o.ContactEmail})");
    }

    public Task<IReadOnlyList<GeocodedPlace>> SearchAsync(string query, Coordinates? near, CancellationToken ct)
    {
        var o = options.Value;
        var url = $"search?format=jsonv2&addressdetails=1&limit={o.MaxResults}"
            + $"&q={Uri.EscapeDataString(query.Trim().ToLowerInvariant())}";

        // rounded, so searches from nearby points share a cache entry
        if (near is not null)
        {
            var lat = Math.Round(near.Lat, 2);
            var lon = Math.Round(near.Lon, 2);
            url += $"&viewbox={F(lon - ViewboxHalfSize)},{F(lat + ViewboxHalfSize)},{F(lon + ViewboxHalfSize)},{F(lat - ViewboxHalfSize)}";
        }

        return CachedAsync<IReadOnlyList<GeocodedPlace>>(url, json => json.EnumerateArray().Select(Map).ToList(), ct);
    }

    public Task<GeocodedPlace?> ReverseAsync(Coordinates point, CancellationToken ct)
    {
        var url = "reverse?format=jsonv2&addressdetails=1&zoom=18"
            + $"&lat={F(Math.Round(point.Lat, 6))}&lon={F(Math.Round(point.Lon, 6))}";

        // a point without an address answers {"error": "Unable to geocode"}
        return CachedAsync(url, json => json.TryGetProperty("error", out _) ? null : Map(json), ct);
    }

    private async Task<T> CachedAsync<T>(string url, Func<JsonElement, T> parse, CancellationToken ct)
    {
        if (cache.TryGetValue(url, out T? cached))
            return cached!;

        var result = await throttle.RunAsync(() => FetchAsync(url, parse, ct), ct);
        cache.Set(url, result, options.Value.CacheDuration);
        return result;
    }

    private async Task<T> FetchAsync<T>(string url, Func<JsonElement, T> parse, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
                throw Unavailable();

            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return parse(json.RootElement);
        }
        catch (HttpRequestException)
        {
            throw Unavailable();
        }
        catch (JsonException)
        {
            throw Unavailable();
        }
        // a timeout, not the caller giving up
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw Unavailable();
        }
    }

    internal static GeocodedPlace Map(JsonElement place)
    {
        var address = place.TryGetProperty("address", out var a) ? a : default;
        string? Part(string name) =>
            address.ValueKind == JsonValueKind.Object && address.TryGetProperty(name, out var value) ? value.GetString() : null;

        // "name" is empty for places without one, e.g. a plain house
        var name = place.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } named ? named : Part("amenity");

        var road = Part("road");
        var houseNumber = Part("house_number");
        var street = road is null ? null : houseNumber is null ? road : $"{road} {houseNumber}";

        var osmType = place.GetProperty("osm_type").GetString() switch
        {
            "node" => OsmType.Node,
            "way" => OsmType.Way,
            "relation" => OsmType.Relation,
            _ => (OsmType?)null
        };

        return new GeocodedPlace(
            name,
            street,
            Part("postcode"),
            Part("city") ?? Part("town") ?? Part("village"),
            Part("country"),
            Part("country_code")?.ToLowerInvariant(),
            double.Parse(place.GetProperty("lat").GetString()!, CultureInfo.InvariantCulture),
            double.Parse(place.GetProperty("lon").GetString()!, CultureInfo.InvariantCulture),
            osmType,
            osmType is null ? null : place.GetProperty("osm_id").GetInt64());
    }

    private static string F(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static ServiceUnavailableException Unavailable() =>
        new("The map search is not available right now. Try again in a moment.", "geocoding_unavailable");
}
