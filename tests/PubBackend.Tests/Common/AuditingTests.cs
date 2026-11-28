using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Common;

public class AuditingTests
{
    private sealed class FixedUser(int? id) : ICurrentUser
    {
        public int? Id => id;
    }

    private static HttpCurrentUser CurrentUser(HttpContext? context) => new(new HttpContextAccessor { HttpContext = context });

    private static DefaultHttpContext WithSub(string sub) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, sub)], "test")) };

    [Fact]
    public void The_current_user_comes_from_the_request()
    {
        Assert.Equal(42, CurrentUser(WithSub("42")).Id);
        Assert.Null(CurrentUser(new DefaultHttpContext()).Id);
        Assert.Null(CurrentUser(null).Id);
    }

    [Fact]
    public async Task Synchronous_saves_are_stamped_and_soft_deleted_too()
    {
        var user = await TestUsers.InsertAsync();
        var time = new FakeTimeProvider(new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));
        using var db = TestDatabase.CreateContext(new AuditInterceptor(time, new FixedUser(user.Id)));

        var category = new QuizCategory { Name = $"Sync {Unique.Name()}" };
        db.QuizCategories.Add(category);
        db.SaveChanges();
        Assert.Equal((time.GetUtcNow().UtcDateTime, user.Id), (category.CreatedAt, category.CreatedById));

        time.Advance(TimeSpan.FromHours(1));
        category.Name += "!";
        db.SaveChanges();
        Assert.Equal((time.GetUtcNow().UtcDateTime, user.Id), (category.UpdatedAt!.Value, category.UpdatedById));

        // a row that is not soft deletable is deleted for real, and an unchanged audited row is left as it was
        var country = new Country { Code = await FreeCountryCodeAsync(), Name = "Test" };
        db.Countries.Add(country);
        db.SaveChanges();
        time.Advance(TimeSpan.FromHours(1));
        db.Countries.Remove(country);
        db.SaveChanges();
        Assert.False(await db.Countries.AnyAsync(x => x.Id == country.Id));
        Assert.Equal(time.GetUtcNow().UtcDateTime - TimeSpan.FromHours(1), category.UpdatedAt);

        db.QuizCategories.Remove(category);
        db.SaveChanges();
        var stored = await db.QuizCategories.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == category.Id);
        Assert.Equal((time.GetUtcNow().UtcDateTime, user.Id), (stored.DeletedAt!.Value, stored.DeletedById));
        Assert.False(await db.QuizCategories.AnyAsync(x => x.Id == category.Id));
    }

    private static async Task<string> FreeCountryCodeAsync()
    {
        await using var db = TestDatabase.CreateContext();
        var used = await db.Countries.Select(x => x.Code).ToListAsync();
        return Enumerable.Range('a', 26).Select(c => $"x{(char)c}").First(code => !used.Contains(code));
    }
}
