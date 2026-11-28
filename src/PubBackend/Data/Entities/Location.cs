namespace PubBackend.Data.Entities;

public class Country
{
    public int Id { get; set; }

    // ISO 3166-1 alpha-2, lower case, e.g. "hr"
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;

    public List<City> Cities { get; set; } = [];
}

public class City
{
    public int Id { get; set; }

    public int CountryId { get; set; }
    public Country Country { get; set; } = null!;

    public string Name { get; set; } = null!;

    public List<Location> Locations { get; set; } = [];
}

// A venue where quizzes are held. Picked from OpenStreetMap or placed by a pin on the map;
// the city and country always come from the coordinates.
public class Location : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;
    public string Address { get; set; } = null!;
    public string? PostalCode { get; set; }

    public int CityId { get; set; }
    public City City { get; set; } = null!;

    public double Lat { get; set; }
    public double Lon { get; set; }

    // set when the place came from OpenStreetMap, so the same place is never saved twice
    public OsmType? OsmType { get; set; }
    public long? OsmId { get; set; }

    // null means the frontend shows its default image
    public string? ProfileImage { get; set; }

    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }
}

public enum OsmType : short
{
    Node = 1,
    Way = 2,
    Relation = 3
}
