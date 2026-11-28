using Microsoft.EntityFrameworkCore;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Dtos;
using PubBackend.Geocoding;

namespace PubBackend.Services;

public sealed record SavedLocation(LocationDto Location, bool Created);

public sealed class LocationService(PubDbContext db, IGeocoder geocoder, TimeProvider time)
{
    // a new place closer than this to a saved one is probably the same venue
    public const double DuplicateRadiusMeters = 50;

    private const double EarthRadiusKm = 6371;
    private const double ToRadians = Math.PI / 180;
    private const double MetersPerDegreeLat = 111_320;

    public Task<PagedResult<LocationDto>> SearchAsync(LocationSearchRequest request, PageRequest page, CancellationToken ct)
    {
        var query = Filter(db.Locations, request.Search);

        return request.GetNear() is { } near
            ? ToDto(Rank(query, near).OrderBy(x => x.DistanceKm).ThenBy(x => x.Location.Id)).ToPagedResultAsync(page, ct)
            : ToDto(query.OrderBy(x => x.Name).ThenBy(x => x.Id)).ToPagedResultAsync(page, ct);
    }

    public async Task<LocationDto> GetAsync(int id, CancellationToken ct) =>
        await ToDto(db.Locations.Where(x => x.Id == id)).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException("Location not found.");

    // map search; places that are already saved say so, so the organizer picks the saved one
    public async Task<IReadOnlyList<PlaceCandidateDto>> GeocodeAsync(GeocodeRequest request, CancellationToken ct)
    {
        var places = await geocoder.SearchAsync(request.Query, request.GetNear(), ct);
        var saved = await SavedOsmPlacesAsync(places, ct);
        return places.Select(p => ToCandidate(p, saved)).ToList();
    }

    // what is at a dropped pin, to prefill the form, and the saved places right next to it
    public async Task<PinLookupDto> LookupPinAsync(PinRequest request, CancellationToken ct)
    {
        var point = new Coordinates(request.Lat!.Value, request.Lon!.Value);
        var place = await geocoder.ReverseAsync(point, ct);
        var nearby = await NearbyAsync(point, ct);

        if (place is null)
            return new PinLookupDto(null, nearby);

        var saved = await SavedOsmPlacesAsync([place], ct);
        return new PinLookupDto(ToCandidate(place, saved), nearby);
    }

    public async Task<SavedLocation> CreateAsync(int userId, CreateLocationRequest request, CancellationToken ct)
    {
        var point = new Coordinates(request.Lat!.Value, request.Lon!.Value);

        // the same OpenStreetMap place is never saved twice: the saved one is the answer
        if (request.OsmId is { } osmId)
        {
            var existingId = await db.Locations
                .Where(x => x.OsmType == request.OsmType && x.OsmId == osmId)
                .Select(x => (int?)x.Id)
                .SingleOrDefaultAsync(ct);

            if (existingId is { } id)
                return new SavedLocation(await GetAsync(id, ct), Created: false);
        }

        if (!request.ConfirmNew)
        {
            var nearby = await NearbyAsync(point, ct);
            if (nearby.Count > 0)
                throw new ConflictException(
                    "There are saved places right next to this one. Is it one of them?",
                    "nearby_locations",
                    new Dictionary<string, object?> { ["nearby"] = nearby });
        }

        var location = new Location
        {
            Name = request.Name.Trim(),
            Address = request.Address.Trim(),
            PostalCode = Blank(request.PostalCode),
            City = await CityAtAsync(point, ct),
            Lat = point.Lat,
            Lon = point.Lon,
            OsmType = request.OsmType,
            OsmId = request.OsmId,
            CreatedById = userId,
            CreatedAt = time.GetUtcNow().UtcDateTime
        };

        db.Locations.Add(location);
        await db.SaveChangesAsync(ct);

        return new SavedLocation(await GetAsync(location.Id, ct), Created: true);
    }

    public async Task<LocationDto> UpdateAsync(int id, UpdateLocationRequest request, CancellationToken ct)
    {
        var location = await db.Locations.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Location not found.");

        var point = new Coordinates(request.Lat!.Value, request.Lon!.Value);

        // a moved pin can be in another city
        if (location.Lat != point.Lat || location.Lon != point.Lon)
            location.City = await CityAtAsync(point, ct);

        location.Name = request.Name.Trim();
        location.Address = request.Address.Trim();
        location.PostalCode = Blank(request.PostalCode);
        location.Lat = point.Lat;
        location.Lon = point.Lon;
        await db.SaveChangesAsync(ct);

        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var location = await db.Locations.SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Location not found.");

        // quizzes are no longer held there
        db.QuizLocations.RemoveRange(await db.QuizLocations.Where(x => x.LocationId == id).ToListAsync(ct));
        db.Locations.Remove(location);
        await db.SaveChangesAsync(ct);
    }

    // City and country always come from the coordinates, never from what the client typed,
    // so a place is always filed under the city it really is in.
    private async Task<City> CityAtAsync(Coordinates point, CancellationToken ct)
    {
        var place = await geocoder.ReverseAsync(point, ct);
        if (place?.City is not { } cityName || place.Country is not { } countryName || place.CountryCode is not { } code)
            throw new BadRequestException("That spot is not in a town or city. Move the pin onto the venue.", "no_city");

        var country = await db.Countries.SingleOrDefaultAsync(x => x.Code == code, ct);
        if (country is null)
            return new City { Name = cityName, Country = new Country { Code = code, Name = countryName } };

        return await db.Cities.SingleOrDefaultAsync(x => x.CountryId == country.Id && x.Name == cityName, ct)
            ?? new City { Name = cityName, Country = country };
    }

    private async Task<List<LocationDto>> NearbyAsync(Coordinates point, CancellationToken ct)
    {
        // a box around the point narrows the search with the (lat, lon) index before the exact distance
        var dLat = DuplicateRadiusMeters / MetersPerDegreeLat;
        var dLon = dLat / Math.Max(Math.Cos(point.Lat * ToRadians), 0.01);
        var box = db.Locations.Where(x =>
            x.Lat >= point.Lat - dLat && x.Lat <= point.Lat + dLat &&
            x.Lon >= point.Lon - dLon && x.Lon <= point.Lon + dLon);

        return await ToDto(Rank(box, point)
                .Where(x => x.DistanceKm <= DuplicateRadiusMeters / 1000)
                .OrderBy(x => x.DistanceKm))
            .ToListAsync(ct);
    }

    private sealed record SavedOsmPlace(OsmType? OsmType, long? OsmId, int LocationId);

    private async Task<List<SavedOsmPlace>> SavedOsmPlacesAsync(IReadOnlyList<GeocodedPlace> places, CancellationToken ct)
    {
        var osmIds = places.Where(p => p.OsmId != null).Select(p => p.OsmId).ToList();

        return await db.Locations
            .Where(x => x.OsmId != null && osmIds.Contains(x.OsmId))
            .Select(x => new SavedOsmPlace(x.OsmType, x.OsmId, x.Id))
            .ToListAsync(ct);
    }

    private static PlaceCandidateDto ToCandidate(GeocodedPlace p, List<SavedOsmPlace> saved) =>
        new(p.Name, p.Address, p.PostalCode, p.City, p.Country, p.CountryCode, p.Lat, p.Lon, p.OsmType, p.OsmId,
            saved.Where(s => s.OsmType == p.OsmType && s.OsmId == p.OsmId).Select(s => (int?)s.LocationId).FirstOrDefault());

    // every word must appear in the name, address, city or country, ignoring case and diacritics
    private static IQueryable<Location> Filter(IQueryable<Location> query, string? search)
    {
        foreach (var word in LikePattern.Words(search))
        {
            var pattern = LikePattern.Contains(word);
            query = query.Where(x =>
                EF.Functions.ILike(EF.Functions.Unaccent(x.Name), EF.Functions.Unaccent(pattern), LikePattern.EscapeCharacter) ||
                EF.Functions.ILike(EF.Functions.Unaccent(x.Address), EF.Functions.Unaccent(pattern), LikePattern.EscapeCharacter) ||
                EF.Functions.ILike(EF.Functions.Unaccent(x.City.Name), EF.Functions.Unaccent(pattern), LikePattern.EscapeCharacter) ||
                EF.Functions.ILike(EF.Functions.Unaccent(x.City.Country.Name), EF.Functions.Unaccent(pattern), LikePattern.EscapeCharacter));
        }

        return query;
    }

    // Only used inside queries: EF turns it into SQL and never constructs it, so it must not have
    // code of its own (an initializer would be a line that never runs)
    private sealed class Ranked
    {
        public required Location Location { get; init; }
        public required double DistanceKm { get; init; }
    }

    // great-circle distance (haversine), computed by Postgres
    private static IQueryable<Ranked> Rank(IQueryable<Location> query, Coordinates p) =>
        query.Select(x => new Ranked
        {
            Location = x,
            DistanceKm = EarthRadiusKm * 2 * Math.Asin(Math.Sqrt(
                Math.Pow(Math.Sin((x.Lat - p.Lat) * ToRadians / 2), 2) +
                Math.Cos(p.Lat * ToRadians) * Math.Cos(x.Lat * ToRadians) *
                Math.Pow(Math.Sin((x.Lon - p.Lon) * ToRadians / 2), 2)))
        });

    private static IQueryable<LocationDto> ToDto(IQueryable<Ranked> query) =>
        query.Select(x => new LocationDto(
            x.Location.Id, x.Location.Name, x.Location.Address, x.Location.PostalCode,
            x.Location.City.Name, x.Location.City.Country.Name, x.Location.City.Country.Code,
            x.Location.Lat, x.Location.Lon, x.Location.ProfileImage, x.DistanceKm));

    private static IQueryable<LocationDto> ToDto(IQueryable<Location> query) =>
        query.Select(x => new LocationDto(
            x.Id, x.Name, x.Address, x.PostalCode,
            x.City.Name, x.City.Country.Name, x.City.Country.Code,
            x.Lat, x.Lon, x.ProfileImage, null));

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
