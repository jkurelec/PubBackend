using Microsoft.EntityFrameworkCore;
using PubBackend.Data.Entities;

namespace PubBackend.Data;

public class PubDbContext(DbContextOptions<PubDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<UserExternalLogin> UserExternalLogins => Set<UserExternalLogin>();
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<City> Cities => Set<City>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<OrganizationInvitation> OrganizationInvitations => Set<OrganizationInvitation>();
    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<QuizCategory> QuizCategories => Set<QuizCategory>();
    public DbSet<QuizCategoryLink> QuizCategoryLinks => Set<QuizCategoryLink>();
    public DbSet<QuizLocation> QuizLocations => Set<QuizLocation>();
    public DbSet<QuizHost> QuizHosts => Set<QuizHost>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<TeamRequest> TeamRequests => Set<TeamRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("citext");
        // search that ignores diacritics: "cakovec" finds Čakovec
        modelBuilder.HasPostgresExtension("unaccent");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PubDbContext).Assembly);
        modelBuilder.HideSoftDeleted();
    }
}
