using PubBackend.Data.Entities;
using PubBackend.Geocoding;

namespace PubBackend.Tests.Infrastructure;

// Stands in for Nominatim. By default every point is in Zagreb and searches find nothing;
// a test replaces Search or Reverse for what it needs. Reset() runs before every test.
public sealed class FakeGeocoder : IGeocoder
{
    public Func<string, Coordinates?, IReadOnlyList<GeocodedPlace>> Search { get; set; } = null!;
    public Func<Coordinates, GeocodedPlace?> Reverse { get; set; } = null!;
    public List<(string Query, Coordinates? Near)> Searches { get; } = [];

    public FakeGeocoder() => Reset();

    public void Reset()
    {
        Search = (_, _) => [];
        Reverse = p => Place(p.Lat, p.Lon);
        Searches.Clear();
    }

    public Task<IReadOnlyList<GeocodedPlace>> SearchAsync(string query, Coordinates? near, CancellationToken ct)
    {
        Searches.Add((query, near));
        return Task.FromResult(Search(query, near));
    }

    public Task<GeocodedPlace?> ReverseAsync(Coordinates point, CancellationToken ct) =>
        Task.FromResult(Reverse(point));

    public static GeocodedPlace Place(double lat, double lon,
        string? name = null, string? city = "Zagreb", string? country = "Hrvatska", string? countryCode = "hr",
        OsmType? osmType = null, long? osmId = null) =>
        new(name, "Ilica 1", "10000", city, country, countryCode, lat, lon, osmType, osmId);

    // a random point in Croatia; tests use their own points, so the 50 m duplicate check never mixes them up
    public static Coordinates RandomPoint() =>
        new(Math.Round(44.5 + Random.Shared.NextDouble() * 1.5, 6), Math.Round(14.5 + Random.Shared.NextDouble() * 3, 6));

    public static long RandomOsmId() => Random.Shared.NextInt64(1, long.MaxValue);
}
