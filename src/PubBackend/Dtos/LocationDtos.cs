using System.ComponentModel.DataAnnotations;
using PubBackend.Data.Entities;
using PubBackend.Geocoding;

namespace PubBackend.Dtos;

// DistanceKm is set when the list was sorted by distance from a point
public sealed record LocationDto(
    int Id,
    string Name,
    string Address,
    string? PostalCode,
    string City,
    string Country,
    string CountryCode,
    double Lat,
    double Lon,
    string? ProfileImage,
    double? DistanceKm = null);

// a place found on the map; ExistingLocationId is set when it is already saved
public sealed record PlaceCandidateDto(
    string? Name,
    string? Address,
    string? PostalCode,
    string? City,
    string? Country,
    string? CountryCode,
    double Lat,
    double Lon,
    OsmType? OsmType,
    long? OsmId,
    int? ExistingLocationId);

// what is at a dropped pin, and the saved places right next to it
public sealed record PinLookupDto(PlaceCandidateDto? Place, IReadOnlyList<LocationDto> Nearby);

// an optional point, e.g. the organizer's position: both coordinates or neither
public abstract class NearPointRequest : IValidatableObject
{
    [Range(-90, 90)]
    public double? NearLat { get; set; }

    [Range(-180, 180)]
    public double? NearLon { get; set; }

    // a method and not a property, so the model binder leaves it alone
    public Coordinates? GetNear() => NearLat is null ? null : new Coordinates(NearLat.Value, NearLon!.Value);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (NearLat.HasValue != NearLon.HasValue)
            yield return new ValidationResult("Send both nearLat and nearLon, or neither.", [nameof(NearLat), nameof(NearLon)]);
    }
}

public sealed class LocationSearchRequest : NearPointRequest
{
    [StringLength(100)]
    public string? Search { get; set; }
}

public sealed class GeocodeRequest : NearPointRequest
{
    [Required, StringLength(200, MinimumLength = 2)]
    public string Query { get; set; } = null!;
}

public sealed class PinRequest
{
    [Required, Range(-90, 90)]
    public double? Lat { get; set; }

    [Required, Range(-180, 180)]
    public double? Lon { get; set; }
}

public class LocationDetailsRequest
{
    [Required, StringLength(100, MinimumLength = 1)]
    public string Name { get; set; } = null!;

    [Required, StringLength(200, MinimumLength = 1)]
    public string Address { get; set; } = null!;

    [StringLength(12)]
    public string? PostalCode { get; set; }

    [Required, Range(-90, 90)]
    public double? Lat { get; set; }

    [Required, Range(-180, 180)]
    public double? Lon { get; set; }
}

public sealed class CreateLocationRequest : LocationDetailsRequest, IValidatableObject
{
    // the OpenStreetMap place it was picked from; both or neither
    public OsmType? OsmType { get; set; }

    [Range(1, long.MaxValue)]
    public long? OsmId { get; set; }

    // true after the organizer was shown the saved places nearby and said this is a different one
    public bool ConfirmNew { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (OsmType.HasValue != OsmId.HasValue)
            yield return new ValidationResult("Send both osmType and osmId, or neither.", [nameof(OsmType), nameof(OsmId)]);
    }
}

public sealed class UpdateLocationRequest : LocationDetailsRequest;
