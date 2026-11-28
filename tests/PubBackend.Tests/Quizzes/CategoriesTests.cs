using System.Net;
using Microsoft.EntityFrameworkCore;
using PubBackend.Auth;
using PubBackend.Dtos;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Quizzes;

public class CategoriesTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    private async Task<CategoryDto[]> AllAsync() =>
        await (await api.Client(app: null).Get("/categories").Expect(HttpStatusCode.OK)).Read<CategoryDto[]>();

    private static async Task<CategoryDto> CreateAsync(ApiClient admin, string name, int? parentId = null) =>
        await (await admin.Post("/categories", new CategoryRequest { Name = name, ParentId = parentId })
            .Expect(HttpStatusCode.Created)).Read<CategoryDto>();

    [Fact]
    public async Task Everyone_reads_the_categories_starting_with_the_starter_set()
    {
        var all = await AllAsync();

        var sport = all.Single(x => x.Name == "Sport" && x.ParentId == null);
        Assert.Contains(all, x => x.Name == "Football" && x.ParentId == sport.Id);
        Assert.Contains(all, x => x.Name == "General knowledge" && x.ParentId == null);
    }

    [Fact]
    public async Task Admins_build_a_tree_of_any_depth()
    {
        var admin = await api.AdminAsync();
        var tag = Unique.Name();

        var response = await admin.Post("/categories", new CategoryRequest { Name = $"  Top {tag} " }).Expect(HttpStatusCode.Created);
        var top = await response.Read<CategoryDto>();
        Assert.Equal($"/categories/{top.Id}", response.Headers.Location!.OriginalString);
        var middle = await CreateAsync(admin, $"Middle {tag}", top.Id);
        var bottom = await CreateAsync(admin, $"Bottom {tag}", middle.Id);

        Assert.Equal(new CategoryDto(top.Id, $"Top {tag}", null), top);
        var all = await AllAsync();
        Assert.Contains(middle, all);
        Assert.Contains(bottom, all);
    }

    [Fact]
    public async Task Names_are_unique_under_the_same_parent()
    {
        var admin = await api.AdminAsync();
        var first = await CreateAsync(admin, $"First {Unique.Name()}");
        var second = await CreateAsync(admin, $"Second {Unique.Name()}");
        await CreateAsync(admin, "Shared name", first.Id);

        await CreateAsync(admin, "Shared name", second.Id);
        await admin.Post("/categories", new CategoryRequest { Name = "SHARED NAME", ParentId = first.Id })
            .Expect(HttpStatusCode.Conflict, "name_taken");
        // the starter "Music" is a top level category, so another one can not be
        await admin.Post("/categories", new CategoryRequest { Name = "music" }).Expect(HttpStatusCode.Conflict, "name_taken");
    }

    [Fact]
    public async Task Creating_is_for_admins_under_a_parent_that_exists()
    {
        var admin = await api.AdminAsync();
        var organizer = (await api.RegisterAsync(ClientApp.Organizer)).Client;

        await organizer.Post("/categories", new CategoryRequest { Name = "Organizer's" }).Expect(HttpStatusCode.Forbidden);
        await admin.Post("/categories", new CategoryRequest { Name = "Orphan", ParentId = 999999999 })
            .Expect(HttpStatusCode.BadRequest, "unknown_category");
        await admin.Post("/categories", new CategoryRequest { Name = "x" }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Admins_rename_and_move_but_never_into_a_loop()
    {
        var admin = await api.AdminAsync();
        var tag = Unique.Name();
        var top = await CreateAsync(admin, $"Top {tag}");
        var child = await CreateAsync(admin, $"Child {tag}", top.Id);
        var sibling = await CreateAsync(admin, $"Sibling {tag}", top.Id);
        var other = await CreateAsync(admin, $"Other {tag}");

        var moved = await (await admin.Put($"/categories/{child.Id}", new CategoryRequest { Name = $"Moved {tag}", ParentId = other.Id })
            .Expect(HttpStatusCode.OK)).Read<CategoryDto>();
        Assert.Equal(new CategoryDto(child.Id, $"Moved {tag}", other.Id), moved);

        var topLevel = await (await admin.Put($"/categories/{child.Id}", new CategoryRequest { Name = $"Moved {tag}" })
            .Expect(HttpStatusCode.OK)).Read<CategoryDto>();
        Assert.Null(topLevel.ParentId);

        await admin.Put($"/categories/{top.Id}", new CategoryRequest { Name = top.Name, ParentId = sibling.Id })
            .Expect(HttpStatusCode.BadRequest, "category_cycle");
        await admin.Put($"/categories/{top.Id}", new CategoryRequest { Name = top.Name, ParentId = top.Id })
            .Expect(HttpStatusCode.BadRequest, "category_cycle");
        await admin.Put($"/categories/{sibling.Id}", new CategoryRequest { Name = other.Name })
            .Expect(HttpStatusCode.Conflict, "name_taken");
        await admin.Put("/categories/999999999", new CategoryRequest { Name = "Nothing" }).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_unused_categories_are_deleted_and_they_are_kept()
    {
        var admin = await api.AdminAsync();
        var tag = Unique.Name();
        var parent = await CreateAsync(admin, $"Parent {tag}");
        var child = await CreateAsync(admin, $"Child {tag}", parent.Id);
        var owner = await api.RegisterAsync(ClientApp.Organizer);
        var org = await (await owner.Client.Post("/organizations", new OrganizationNameRequest { Name = $"Org {tag}" })
            .Expect(HttpStatusCode.Created)).Read<OrganizationDto>();
        var quiz = await (await owner.Client.Post("/quizzes", new CreateQuizRequest
        {
            OrganizationId = org.Id, Name = "Kviz", CategoryIds = [child.Id], LocationIds = [await TestData.LocationAsync()]
        }).Expect(HttpStatusCode.Created)).Read<QuizDto>();

        await admin.Delete($"/categories/{parent.Id}").Expect(HttpStatusCode.Conflict, "category_in_use");
        await admin.Delete($"/categories/{child.Id}").Expect(HttpStatusCode.Conflict, "category_in_use");

        // a deleted quiz no longer uses it
        await owner.Client.Delete($"/quizzes/{quiz.Id}").Expect(HttpStatusCode.NoContent);
        await admin.Delete($"/categories/{child.Id}").Expect(HttpStatusCode.NoContent);
        await admin.Delete($"/categories/{child.Id}").Expect(HttpStatusCode.NotFound);
        await admin.Delete($"/categories/{parent.Id}").Expect(HttpStatusCode.NoContent);

        Assert.DoesNotContain(await AllAsync(), x => x.Id == parent.Id);
        await using var db = TestDatabase.CreateContext();
        Assert.NotNull((await db.QuizCategories.IgnoreQueryFilters().SingleAsync(x => x.Id == child.Id)).DeletedAt);
        // and the name is free again
        await CreateAsync(admin, $"Parent {tag}");
    }
}
