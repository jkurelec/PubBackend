using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PubBackend.Data.Entities;

namespace PubBackend.Data.Configurations;

public class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.ToTable("app_user");

        b.Property(x => x.Username).HasColumnType("citext");
        b.Property(x => x.Email).HasColumnType("citext");
        b.Property(x => x.FirstName).HasMaxLength(50);
        b.Property(x => x.LastName).HasMaxLength(50);
        b.Property(x => x.ProfileImage).HasMaxLength(255);
        b.Property(x => x.Rating).HasDefaultValue(1000);
        b.Property(x => x.IsAdmin).HasDefaultValue(false);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");

        b.HasIndex(x => x.Username).IsUnique();
        b.HasIndex(x => x.Email).IsUnique();
    }
}

public class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> b)
    {
        b.ToTable("user_session", t => t.HasCheckConstraint("ck_user_session_app", "app BETWEEN 1 AND 3"));

        b.Property(x => x.App).HasConversion<short>();
        b.Property(x => x.TokenHash).HasMaxLength(32);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.Version).IsRowVersion();

        b.HasOne(x => x.User)
            .WithMany(x => x.Sessions)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasOne(x => x.ReplacedBy)
            .WithMany()
            .HasForeignKey(x => x.ReplacedById)
            .OnDelete(DeleteBehavior.SetNull);

        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.FamilyId);
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.ExpiresAt);
    }
}

public class UserExternalLoginConfiguration : IEntityTypeConfiguration<UserExternalLogin>
{
    public void Configure(EntityTypeBuilder<UserExternalLogin> b)
    {
        b.ToTable("user_external_login");

        b.Property(x => x.Provider).HasMaxLength(30);
        b.Property(x => x.ProviderUserId).HasMaxLength(255);
        b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.LinkedAt).HasDefaultValueSql("now()");

        b.HasOne(x => x.User)
            .WithMany(x => x.ExternalLogins)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // one external account belongs to one user, and a user links each provider once
        b.HasIndex(x => new { x.Provider, x.ProviderUserId }).IsUnique();
        b.HasIndex(x => new { x.UserId, x.Provider }).IsUnique();
    }
}
