using PubBackend.Data.Entities;

namespace PubBackend.Geocoding;

public sealed record Coordinates(double Lat, double Lon);

// A place as the geocoder describes it. Every text field can be missing, OpenStreetMap data is uneven.
public sealed record GeocodedPlace(
    string? Name,
    string? Address,
    string? PostalCode,
    string? City,
    string? Country,
    string? CountryCode,
    double Lat,
    double Lon,
    OsmType? OsmType,
    long? OsmId);

public interface IGeocoder
{
    // free text search, results near "near" first
    Task<IReadOnlyList<GeocodedPlace>> SearchAsync(string query, Coordinates? near, CancellationToken ct);

    // the address at a point, null where there is none (e.g. the sea)
    Task<GeocodedPlace?> ReverseAsync(Coordinates point, CancellationToken ct);
}

public sealed class GeocodingOptions
{
    public const string Section = "Geocoding";

    public string BaseUrl { get; set; } = "https://nominatim.openstreetmap.org/";

    // Nominatim's usage policy wants a contact in the User-Agent; personal, so it comes from user-secrets
    public string ContactEmail { get; set; } = "";

    public int MaxResults { get; set; } = 10;

    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromHours(24);
}
