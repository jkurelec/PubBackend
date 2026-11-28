using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Data.Entities;
using PubBackend.Dtos;
using PubBackend.Geocoding;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Locations;

public class LocationsTests : IClassFixture<PubApiFactory>
{
    private readonly PubApiFactory _api;

    public LocationsTests(PubApiFactory api)
    {
        _api = api;
        _api.Geocoder.Reset();
    }

    private static CreateLocationRequest NewLocation(Coordinates? at = null, string? name = null)
    {
        var point = at ?? FakeGeocoder.RandomPoint();
        return new()
        {
            Name = name ?? $"Pub {Unique.Name()}",
            Address = "Ilica 1",
            PostalCode = "10000",
            Lat = point.Lat,
            Lon = point.Lon
        };
    }

    private async Task<ApiClient> OrganizerAsync() => (await _api.OrganizerAsync()).Client;

    private async Task<LocationDto> CreateAsync(CreateLocationRequest request, ApiClient? organizer = null)
    {
        var response = await (organizer ?? await OrganizerAsync()).Post("/locations", request).Expect(HttpStatusCode.Created);
        return await response.Read<LocationDto>();
    }

    private async Task<LocationDto[]> SearchAsync(string query) =>
        (await (await _api.Client(app: null).Get($"/locations?{query}").Expect(HttpStatusCode.OK))
            .Read<PagedResult<LocationDto>>()).Items.ToArray();

    // ---------- create

    [Fact]
    public async Task Create_takes_city_and_country_from_the_coordinates()
    {
        var at = FakeGeocoder.RandomPoint();
        var city = $"Grad {Unique.Name()}";
        _api.Geocoder.Reverse = p => FakeGeocoder.Place(p.Lat, p.Lon, city: city);
        var request = NewLocation(at);
        request.Name = "  Pub Kvatrić  ";
        request.PostalCode = "   ";
        var organizer = await _api.OrganizerAsync();

        var response = await organizer.Client.Post("/locations", request).Expect(HttpStatusCode.Created);
        var created = await response.Read<LocationDto>();

        Assert.Equal($"/locations/{created.Id}", response.Headers.Location!.AbsolutePath);
        Assert.Equal("Pub Kvatrić", created.Name);
        Assert.Null(created.PostalCode);
        Assert.Equal(city, created.City);
        Assert.Equal("Hrvatska", created.Country);
        Assert.Equal("hr", created.CountryCode);
        Assert.Equal(at.Lat, created.Lat);
        Assert.Null(created.DistanceKm);

        await using var db = TestDatabase.CreateContext();
        Assert.Equal(organizer.Id, (await db.Locations.SingleAsync(x => x.Id == created.Id)).CreatedById);
    }

    [Fact]
    public async Task Create_reuses_the_country_and_city()
    {
        var city = $"Grad {Unique.Name()}";
        _api.Geocoder.Reverse = p => FakeGeocoder.Place(p.Lat, p.Lon, city: city);

        var first = await CreateAsync(NewLocation());
        var second = await CreateAsync(NewLocation());

        await using var db = TestDatabase.CreateContext();
        var ids = await db.Locations.Where(x => x.Id == first.Id || x.Id == second.Id).Select(x => x.CityId).ToListAsync();
        Assert.Single(ids.Distinct());
        Assert.Equal(1, await db.Countries.CountAsync(x => x.Code == "hr"));
    }

    [Fact]
    public async Task Create_adds_a_new_country()
    {
        // "zz" is a user-assigned ISO code, no real country has it
        const string code = "zz";
        await using (var db = TestDatabase.CreateContext())
            await db.Locations.Where(x => x.City.Country.Code == code).ExecuteDeleteAsync();
        await using (var db = TestDatabase.CreateContext())
        {
            await db.Cities.Where(x => x.Country.Code == code).ExecuteDeleteAsync();
            await db.Countries.Where(x => x.Code == code).ExecuteDeleteAsync();
        }
        _api.Geocoder.Reverse = p => FakeGeocoder.Place(p.Lat, p.Lon, city: "Novi grad", country: "Nova zemlja", countryCode: code);

        var created = await CreateAsync(NewLocation());

        Assert.Equal("Nova zemlja", created.Country);
        Assert.Equal(code, created.CountryCode);
    }

    [Theory]
    [InlineData("no place")]
    [InlineData("no city")]
    [InlineData("no country")]
    [InlineData("no country code")]
    public async Task Create_needs_a_spot_in_a_city(string missing)
    {
        _api.Geocoder.Reverse = p => missing switch
        {
            "no place" => null,
            "no city" => FakeGeocoder.Place(p.Lat, p.Lon, city: null),
            "no country" => FakeGeocoder.Place(p.Lat, p.Lon, country: null),
            _ => FakeGeocoder.Place(p.Lat, p.Lon, countryCode: null)
        };

        await (await OrganizerAsync()).Post("/locations", NewLocation()).Expect(HttpStatusCode.BadRequest, "no_city");
    }

    [Fact]
    public async Task Create_returns_the_saved_place_for_the_same_OpenStreetMap_place()
    {
        var osmId = FakeGeocoder.RandomOsmId();
        var request = NewLocation();
        request.OsmType = OsmType.Way;
        request.OsmId = osmId;
        var created = await CreateAsync(request);

        // the same place picked again, even with other text and a slightly moved pin
        var again = NewLocation(new Coordinates(request.Lat!.Value + 0.00001, request.Lon!.Value));
        again.OsmType = OsmType.Way;
        again.OsmId = osmId;
        var response = await (await OrganizerAsync()).Post("/locations", again).Expect(HttpStatusCode.OK);

        Assert.Equal(created.Id, (await response.Read<LocationDto>()).Id);
    }

    [Fact]
    public async Task Same_osm_id_of_another_osm_type_is_another_place()
    {
        var osmId = FakeGeocoder.RandomOsmId();
        var node = NewLocation();
        node.OsmType = OsmType.Node;
        node.OsmId = osmId;
        var relation = NewLocation();
        relation.OsmType = OsmType.Relation;
        relation.OsmId = osmId;

        Assert.NotEqual((await CreateAsync(node)).Id, (await CreateAsync(relation)).Id);
    }

    [Fact]
    public async Task Create_asks_about_saved_places_nearby_unless_confirmed()
    {
        var at = FakeGeocoder.RandomPoint();
        var saved = await CreateAsync(NewLocation(at));

        // about 20 m north
        var close = NewLocation(new Coordinates(at.Lat + 0.00018, at.Lon));
        var response = await (await OrganizerAsync()).Post("/locations", close).Expect(HttpStatusCode.Conflict, "nearby_locations");

        var nearby = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("nearby").EnumerateArray().ToList();
        Assert.Single(nearby);
        Assert.Equal(saved.Id, nearby[0].GetProperty("id").GetInt32());
        Assert.InRange(nearby[0].GetProperty("distanceKm").GetDouble(), 0.015, 0.025);

        close.ConfirmNew = true;
        Assert.NotEqual(saved.Id, (await CreateAsync(close)).Id);
    }

    [Fact]
    public async Task A_place_100_m_away_is_not_nearby()
    {
        var at = FakeGeocoder.RandomPoint();
        await CreateAsync(NewLocation(at));

        await CreateAsync(NewLocation(new Coordinates(at.Lat + 0.0009, at.Lon)));
    }

    [Theory]
    [InlineData("osm type only")]
    [InlineData("osm id only")]
    [InlineData("no name")]
    [InlineData("lat out of range")]
    [InlineData("no lon")]
    public async Task Create_validates_the_request(string problem)
    {
        var request = NewLocation();
        switch (problem)
        {
            case "osm type only": request.OsmType = OsmType.Node; break;
            case "osm id only": request.OsmId = 5; break;
            case "no name": request.Name = ""; break;
            case "lat out of range": request.Lat = 91; break;
            default: request.Lon = null; break;
        }

        await (await OrganizerAsync()).Post("/locations", request).Expect(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(ClientApp.Attendee)]
    public async Task Only_the_organizer_app_adds_places(ClientApp? app)
    {
        var client = app is null ? _api.Client() : (await _api.RegisterAsync(app.Value)).Client;
        var response = await client.Post("/locations", NewLocation());
        Assert.Equal(app is null ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ---------- read and search

    [Fact]
    public async Task Get_is_public()
    {
        var created = await CreateAsync(NewLocation());

        var found = await (await _api.Client(app: null).Get($"/locations/{created.Id}").Expect(HttpStatusCode.OK)).Read<LocationDto>();
        Assert.Equal(created, found);

        await _api.Client().Get("/locations/999999999").Expect(HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Search_ignores_case_and_diacritics_and_needs_every_word()
    {
        var tag = Unique.Name()[..10];
        var cakovec = await CreateAsync(NewLocation(name: $"Pub Čakovečki {tag}"));
        var other = await CreateAsync(NewLocation(name: $"Bar Đurđa {tag}"));

        Assert.Equal([cakovec.Id], (await SearchAsync($"search=CAKOVECKI {tag}")).Select(x => x.Id));
        Assert.Equal([other.Id], (await SearchAsync($"search=durda  {tag}")).Select(x => x.Id));
        Assert.Equal([other.Id, cakovec.Id], (await SearchAsync($"search={tag}")).Select(x => x.Id));
        Assert.Empty(await SearchAsync($"search=cakovecki%20durda%20{tag}"));
    }

    [Fact]
    public async Task Search_looks_at_address_city_and_country()
    {
        var city = $"Grad{Unique.Name()}";
        _api.Geocoder.Reverse = p => FakeGeocoder.Place(p.Lat, p.Lon, city: city);
        var request = NewLocation();
        request.Address = $"Ulica {city}x";
        var created = await CreateAsync(request);

        Assert.Contains(created.Id, (await SearchAsync($"search={city}x")).Select(x => x.Id));
        Assert.Contains(created.Id, (await SearchAsync($"search={city}%20hrvatska")).Select(x => x.Id));
    }

    [Fact]
    public async Task Search_takes_percent_and_underscore_literally()
    {
        var tag = Unique.Name()[..10];
        var literal = await CreateAsync(NewLocation(name: $"Pub 100%_{tag}"));
        await CreateAsync(NewLocation(name: $"Pub 1000x{tag}"));

        // as wildcards, "100%_" would also match "1000x"
        Assert.Equal([literal.Id], (await SearchAsync($"search={Uri.EscapeDataString($"100%_{tag}")}")).Select(x => x.Id));

        // and a backslash is not an escape character
        var backslash = await CreateAsync(NewLocation(name: $"Pub a\\b{tag}"));
        Assert.Equal([backslash.Id], (await SearchAsync($"search={Uri.EscapeDataString($"a\\b{tag}")}")).Select(x => x.Id));
    }

    [Fact]
    public async Task Search_near_a_point_sorts_by_distance()
    {
        var tag = Unique.Name()[..10];
        var at = FakeGeocoder.RandomPoint();
        var far = await CreateAsync(NewLocation(new Coordinates(at.Lat + 0.02, at.Lon), $"Far {tag}"));
        var near = await CreateAsync(NewLocation(new Coordinates(at.Lat + 0.01, at.Lon), $"Near {tag}"));

        var found = await SearchAsync(FormattableString.Invariant($"search={tag}&nearLat={at.Lat}&nearLon={at.Lon}"));

        Assert.Equal([near.Id, far.Id], found.Select(x => x.Id));
        Assert.InRange(found[0].DistanceKm!.Value, 1.05, 1.18);
        Assert.InRange(found[1].DistanceKm!.Value, 2.1, 2.35);
    }

    [Fact]
    public async Task Search_without_words_lists_by_name_and_pages()
    {
        await CreateAsync(NewLocation());
        await CreateAsync(NewLocation());

        var page = await (await _api.Client().Get("/locations?pageSize=1&page=2").Expect(HttpStatusCode.OK))
            .Read<PagedResult<LocationDto>>();

        Assert.Single(page.Items);
        Assert.True(page.TotalCount >= 2);
    }

    [Theory]
    [InlineData("nearLat=45")]
    [InlineData("nearLon=15")]
    [InlineData("nearLat=95&nearLon=15")]
    public async Task Search_near_needs_a_valid_point(string query) =>
        await _api.Client().Get($"/locations?{query}").Expect(HttpStatusCode.BadRequest);

    // ---------- map search and pins

    [Fact]
    public async Task Geocode_marks_places_that_are_already_saved()
    {
        var osmId = FakeGeocoder.RandomOsmId();
        var at = FakeGeocoder.RandomPoint();
        var request = NewLocation(at);
        request.OsmType = OsmType.Node;
        request.OsmId = osmId;
        var saved = await CreateAsync(request);
        _api.Geocoder.Search = (_, _) =>
        [
            FakeGeocoder.Place(at.Lat, at.Lon, "Saved pub", osmType: OsmType.Node, osmId: osmId),
            FakeGeocoder.Place(at.Lat, at.Lon, "Same id, other type", osmType: OsmType.Way, osmId: osmId),
            FakeGeocoder.Place(at.Lat, at.Lon, "New pub", osmType: OsmType.Node, osmId: FakeGeocoder.RandomOsmId()),
            FakeGeocoder.Place(at.Lat, at.Lon, "Without OSM id")
        ];
        var organizer = await OrganizerAsync();

        var candidates = await (await organizer.Get("/locations/geocode?query=pub&nearLat=45.1&nearLon=15.2")
            .Expect(HttpStatusCode.OK)).Read<PlaceCandidateDto[]>();

        Assert.Equal([saved.Id, null, null, null], candidates.Select(x => x.ExistingLocationId));
        Assert.Equal(OsmType.Node, candidates[0].OsmType);
        Assert.Equal(("pub", new Coordinates(45.1, 15.2)), _api.Geocoder.Searches.Single());
    }

    [Fact]
    public async Task Geocode_without_a_point()
    {
        await (await OrganizerAsync()).Get("/locations/geocode?query=kvatric").Expect(HttpStatusCode.OK);
        Assert.Null(_api.Geocoder.Searches.Single().Near);
    }

    [Theory]
    [InlineData("query=a")]
    [InlineData("")]
    public async Task Geocode_needs_a_query(string query) =>
        await (await OrganizerAsync()).Get($"/locations/geocode?{query}").Expect(HttpStatusCode.BadRequest);

    // being logged in to the organizer app is not enough, the map is for members of an organization
    [Fact]
    public async Task Map_lookups_and_adding_are_for_organization_members()
    {
        var notAMember = (await _api.RegisterAsync(ClientApp.Organizer)).Client;

        await notAMember.Get("/locations/geocode?query=pub").Expect(HttpStatusCode.Forbidden, "not_an_organizer");
        await notAMember.Get("/locations/pin?lat=45&lon=15").Expect(HttpStatusCode.Forbidden, "not_an_organizer");
        await notAMember.Post("/locations", NewLocation()).Expect(HttpStatusCode.Forbidden, "not_an_organizer");
    }

    [Fact]
    public async Task Map_lookups_are_for_the_organizer_app()
    {
        var attendee = (await _api.RegisterAsync()).Client;
        await attendee.Get("/locations/geocode?query=pub").Expect(HttpStatusCode.Forbidden);
        await attendee.Get("/locations/pin?lat=45&lon=15").Expect(HttpStatusCode.Forbidden);
        await _api.Client().Get("/locations/pin?lat=45&lon=15").Expect(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Pin_prefills_the_place_and_lists_saved_places_next_to_it()
    {
        var at = FakeGeocoder.RandomPoint();
        var osmId = FakeGeocoder.RandomOsmId();
        var request = NewLocation(at);
        request.OsmType = OsmType.Node;
        request.OsmId = osmId;
        var saved = await CreateAsync(request);
        await CreateAsync(NewLocation(new Coordinates(at.Lat + 0.002, at.Lon)));
        _api.Geocoder.Reverse = p => FakeGeocoder.Place(p.Lat, p.Lon, "Pub at the pin", osmType: OsmType.Node, osmId: osmId);

        var pin = await (await (await OrganizerAsync()).Get(FormattableString.Invariant($"/locations/pin?lat={at.Lat}&lon={at.Lon + 0.0001}"))
            .Expect(HttpStatusCode.OK)).Read<PinLookupDto>();

        Assert.Equal("Pub at the pin", pin.Place!.Name);
        Assert.Equal(saved.Id, pin.Place.ExistingLocationId);
        Assert.Equal([saved.Id], pin.Nearby.Select(x => x.Id));
    }

    [Fact]
    public async Task Pin_where_there_is_no_address()
    {
        _api.Geocoder.Reverse = _ => null;

        var pin = await (await (await OrganizerAsync()).Get("/locations/pin?lat=43&lon=16").Expect(HttpStatusCode.OK))
            .Read<PinLookupDto>();

        Assert.Null(pin.Place);
    }

    [Theory]
    [InlineData("lat=45")]
    [InlineData("lat=45&lon=181")]
    public async Task Pin_needs_a_valid_point(string query) =>
        await (await OrganizerAsync()).Get($"/locations/pin?{query}").Expect(HttpStatusCode.BadRequest);

    // ---------- admin

    [Fact]
    public async Task Admin_updates_a_place_and_a_moved_pin_changes_the_city()
    {
        var created = await CreateAsync(NewLocation());
        var admin = await _api.AdminAsync();
        var city = $"Grad {Unique.Name()}";
        _api.Geocoder.Reverse = p => FakeGeocoder.Place(p.Lat, p.Lon, city: city);

        var update = new UpdateLocationRequest
        {
            Name = " Novo ime ", Address = "Tkalčićeva 1", PostalCode = "10001", Lat = created.Lat + 0.01, Lon = created.Lon
        };
        var updated = await (await admin.Put($"/locations/{created.Id}", update).Expect(HttpStatusCode.OK)).Read<LocationDto>();

        Assert.Equal("Novo ime", updated.Name);
        Assert.Equal("10001", updated.PostalCode);
        Assert.Equal(city, updated.City);
        Assert.Equal(created.Lat + 0.01, updated.Lat);
    }

    [Fact]
    public async Task Moving_only_the_longitude_also_checks_the_city()
    {
        var created = await CreateAsync(NewLocation());
        var city = $"Grad {Unique.Name()}";
        _api.Geocoder.Reverse = p => FakeGeocoder.Place(p.Lat, p.Lon, city: city);

        var updated = await (await (await _api.AdminAsync()).Put($"/locations/{created.Id}", new UpdateLocationRequest
        {
            Name = created.Name, Address = created.Address, Lat = created.Lat, Lon = created.Lon + 0.01
        }).Expect(HttpStatusCode.OK)).Read<LocationDto>();

        Assert.Equal(city, updated.City);
        Assert.Null(updated.PostalCode);
    }

    [Fact]
    public async Task An_update_without_moving_the_pin_keeps_the_city()
    {
        var created = await CreateAsync(NewLocation());
        _api.Geocoder.Reverse = _ => throw new InvalidOperationException("the pin did not move, no lookup expected");

        var updated = await (await (await _api.AdminAsync()).Put($"/locations/{created.Id}", new UpdateLocationRequest
        {
            Name = "Renamed", Address = created.Address, Lat = created.Lat, Lon = created.Lon
        }).Expect(HttpStatusCode.OK)).Read<LocationDto>();

        Assert.Equal("Renamed", updated.Name);
        Assert.Equal(created.City, updated.City);
    }

    [Fact]
    public async Task Admin_deletes_a_place()
    {
        var created = await CreateAsync(NewLocation());
        var admin = await _api.AdminAsync();

        await admin.Delete($"/locations/{created.Id}").Expect(HttpStatusCode.NoContent);
        await admin.Delete($"/locations/{created.Id}").Expect(HttpStatusCode.NotFound);
        await admin.Put($"/locations/{created.Id}", new UpdateLocationRequest { Name = "x", Address = "y", Lat = 45, Lon = 15 })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_the_admin_app_edits_places()
    {
        var created = await CreateAsync(NewLocation());
        var organizer = await OrganizerAsync();

        await organizer.Put($"/locations/{created.Id}", new UpdateLocationRequest { Name = "x", Address = "y", Lat = 45, Lon = 15 })
            .Expect(HttpStatusCode.Forbidden);
        await organizer.Delete($"/locations/{created.Id}").Expect(HttpStatusCode.Forbidden);
    }
}
