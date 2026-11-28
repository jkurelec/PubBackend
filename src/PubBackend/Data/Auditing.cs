using System.Linq.Expressions;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.IdentityModel.JsonWebTokens;
using PubBackend.Data.Entities;

namespace PubBackend.Data;

// when and by whom a row was created and last changed; filled in on save by AuditInterceptor
public interface IAudited
{
    DateTime CreatedAt { get; set; }
    int? CreatedById { get; set; }
    DateTime? UpdatedAt { get; set; }
    int? UpdatedById { get; set; }
}

// Rows are never deleted, only marked. Removing such an entity from the context marks it on save,
// and a query filter hides marked rows from every query (IgnoreQueryFilters shows them again).
public interface ISoftDeletable
{
    DateTime? DeletedAt { get; set; }
    int? DeletedById { get; set; }
}

// the logged in user of the current request, for the "by" columns; null outside a request or before login
public interface ICurrentUser
{
    int? Id { get; }
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public int? Id =>
        int.TryParse(accessor.HttpContext?.User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;
}

public sealed class AuditInterceptor(TimeProvider time, ICurrentUser currentUser) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context!);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context!);
        return ValueTask.FromResult(result);
    }

    private void Stamp(DbContext context)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var by = currentUser.Id;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Deleted && entry.Entity is ISoftDeletable deletable)
            {
                entry.State = EntityState.Modified;
                deletable.DeletedAt = now;
                deletable.DeletedById = by;
                continue;
            }

            if (entry.Entity is not IAudited audited)
                continue;

            if (entry.State == EntityState.Added)
            {
                audited.CreatedAt = now;
                audited.CreatedById ??= by;
            }
            else if (entry.State == EntityState.Modified)
            {
                audited.UpdatedAt = now;
                audited.UpdatedById = by;
            }
        }
    }
}

public static class AuditingModel
{
    // the audit columns' foreign keys, for an entity that is audited and soft deletable
    public static void HasAuditColumns<T>(this EntityTypeBuilder<T> b) where T : class, IAudited, ISoftDeletable
    {
        b.Property(nameof(IAudited.CreatedAt)).HasDefaultValueSql("now()");

        foreach (var by in new[] { nameof(IAudited.CreatedById), nameof(IAudited.UpdatedById), nameof(ISoftDeletable.DeletedById) })
            b.HasOne<AppUser>().WithMany().HasForeignKey(by).OnDelete(DeleteBehavior.Restrict);
    }

    // hides soft deleted rows of every ISoftDeletable entity
    public static void HideSoftDeleted(this ModelBuilder modelBuilder)
    {
        foreach (var type in modelBuilder.Model.GetEntityTypes().Where(t => typeof(ISoftDeletable).IsAssignableFrom(t.ClrType)))
        {
            var x = Expression.Parameter(type.ClrType, "x");
            var notDeleted = Expression.Equal(
                Expression.Property(x, nameof(ISoftDeletable.DeletedAt)),
                Expression.Constant(null, typeof(DateTime?)));

            modelBuilder.Entity(type.ClrType).HasQueryFilter(Expression.Lambda(notDeleted, x));
        }
    }
}
