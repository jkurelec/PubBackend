using Microsoft.EntityFrameworkCore;
using PubBackend.Data.Entities;

namespace PubBackend.Data;

public class PubDbContext(DbContextOptions<PubDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<UserExternalLogin> UserExternalLogins => Set<UserExternalLogin>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("citext");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PubDbContext).Assembly);
    }
}
