using System.Net;
using Microsoft.EntityFrameworkCore;
using PubBackend.Data.Entities;
using PubBackend.Dtos;

namespace PubBackend.Tests.Infrastructure;

// rows that tests need but that are not what they test
public static class TestData
{
    // a saved place in a new Croatian city, written straight to the database (no geocoding)
    public static async Task<int> LocationAsync()
    {
        await using var db = TestDatabase.CreateContext();
        var country = await db.Countries.SingleOrDefaultAsync(x => x.Code == "hr") ?? new Country { Code = "hr", Name = "Hrvatska" };
        var location = new Location
        {
            Name = $"Pub {Unique.Name()}",
            Address = "Ilica 1",
            City = new City { Country = country, Name = Unique.Name() },
            Lat = 45.81,
            Lon = 15.97
        };
        db.Locations.Add(location);
        await db.SaveChangesAsync();
        return location.Id;
    }

    public static async Task<int> CategoryAsync(int? parentId = null)
    {
        await using var db = TestDatabase.CreateContext();
        var category = new QuizCategory { Name = $"Category {Unique.Name()}", ParentId = parentId };
        db.QuizCategories.Add(category);
        await db.SaveChangesAsync();
        return category.Id;
    }

    // a quiz of the organization, created through the API by its owner or an admin
    public static async Task<QuizDto> NewQuizAsync(this ApiClient manager, int organizationId, string? name = null) =>
        await (await manager.Post("/quizzes", new CreateQuizRequest
        {
            OrganizationId = organizationId,
            Name = name ?? $"Quiz {Unique.Name()}",
            CategoryIds = [await CategoryAsync()],
            LocationIds = [await LocationAsync()]
        }).Expect(HttpStatusCode.Created)).Read<QuizDto>();
}
