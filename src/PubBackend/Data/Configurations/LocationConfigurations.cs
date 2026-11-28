using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PubBackend.Data.Entities;

namespace PubBackend.Data.Configurations;

public class CountryConfiguration : IEntityTypeConfiguration<Country>
{
    public void Configure(EntityTypeBuilder<Country> b)
    {
        b.ToTable("country", t => t.HasCheckConstraint("ck_country_code", "code ~ '^[a-z]{2}$'"));

        b.Property(x => x.Code).HasMaxLength(2).IsFixedLength();
        b.Property(x => x.Name).HasMaxLength(100);

        b.HasIndex(x => x.Code).IsUnique();
    }
}

public class CityConfiguration : IEntityTypeConfiguration<City>
{
    public void Configure(EntityTypeBuilder<City> b)
    {
        b.ToTable("city");

        b.Property(x => x.Name).HasMaxLength(100);

        b.HasOne(x => x.Country)
            .WithMany(x => x.Cities)
            .HasForeignKey(x => x.CountryId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.CountryId, x.Name }).IsUnique();
    }
}

public class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> b)
    {
        b.ToTable("location", t =>
        {
            t.HasCheckConstraint("ck_location_lat", "lat BETWEEN -90 AND 90");
            t.HasCheckConstraint("ck_location_lon", "lon BETWEEN -180 AND 180");
            t.HasCheckConstraint("ck_location_osm_type", "osm_type BETWEEN 1 AND 3");
            // an OpenStreetMap place has both, a pinned place neither
            t.HasCheckConstraint("ck_location_osm", "(osm_type IS NULL) = (osm_id IS NULL)");
        });

        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Address).HasMaxLength(200);
        b.Property(x => x.PostalCode).HasMaxLength(12);
        b.Property(x => x.ProfileImage).HasMaxLength(255);
        b.Property(x => x.OsmType).HasConversion<short>();
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");

        b.HasOne(x => x.City)
            .WithMany(x => x.Locations)
            .HasForeignKey(x => x.CityId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(x => x.CreatedBy)
            .WithMany()
            .HasForeignKey(x => x.CreatedById)
            .OnDelete(DeleteBehavior.SetNull);

        b.HasIndex(x => new { x.OsmType, x.OsmId })
            .IsUnique()
            .HasFilter("osm_id IS NOT NULL");

        // nearby lookups narrow by latitude first
        b.HasIndex(x => new { x.Lat, x.Lon });
        b.HasIndex(x => x.CityId);
        b.HasIndex(x => x.CreatedById);
    }
}
