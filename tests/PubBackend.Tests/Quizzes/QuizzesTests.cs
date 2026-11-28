using System.Net;
using Microsoft.EntityFrameworkCore;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Data.Entities;
using PubBackend.Dtos;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Quizzes;

public class QuizzesTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    private sealed record Org(int Id, TestUser Owner);

    private async Task<Org> NewOrgAsync()
    {
        var owner = await api.RegisterAsync(ClientApp.Organizer);
        var created = await (await owner.Client.Post("/organizations", new OrganizationNameRequest { Name = $"Org {Unique.Name()}" })
            .Expect(HttpStatusCode.Created)).Read<OrganizationDto>();
        return new Org(created.Id, owner);
    }

    // a new user who was invited with the role (and quizzes, for a host) and accepted
    private async Task<TestUser> JoinAsync(Org org, OrganizationRole role, params QuizAssignmentRequest[] quizzes)
    {
        var user = await api.RegisterAsync(ClientApp.Organizer);
        var invitation = await InviteAsync(org, user.Id, role, quizzes);
        await user.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);
        return user;
    }

    private static async Task<InvitationDto> InviteAsync(Org org, int userId, OrganizationRole role, params QuizAssignmentRequest[] quizzes) =>
        await (await org.Owner.Client.Post($"/organizations/{org.Id}/invitations",
                new InviteMemberRequest { UserId = userId, Role = role, Quizzes = [.. quizzes] })
            .Expect(HttpStatusCode.Created)).Read<InvitationDto>();

    private static QuizAssignmentRequest Assign(int quizId, bool editions = false, bool questions = false, bool applications = false) =>
        new() { QuizId = quizId, ManageEditions = editions, ManageQuestions = questions, ManageApplications = applications };

    private static async Task<CreateQuizRequest> RequestAsync(int organizationId, string? name = null, params int[] categories) => new()
    {
        OrganizationId = organizationId,
        Name = name ?? $"Quiz {Unique.Name()}",
        CategoryIds = categories.Length > 0 ? [.. categories] : [await TestData.CategoryAsync()],
        LocationIds = [await TestData.LocationAsync()]
    };

    private static async Task<QuizDto> CreateAsync(ApiClient by, CreateQuizRequest request) =>
        await (await by.Post("/quizzes", request).Expect(HttpStatusCode.Created)).Read<QuizDto>();

    private async Task<QuizDto> GetAsync(int id) =>
        await (await api.Client(app: null).Get($"/quizzes/{id}").Expect(HttpStatusCode.OK)).Read<QuizDto>();

    private static async Task<MyQuizDto[]> MineAsync(TestUser user) =>
        await (await user.Client.Get("/quizzes/mine").Expect(HttpStatusCode.OK)).Read<MyQuizDto[]>();

    private static async Task<QuizHostDto[]> HostsAsync(ApiClient by, int quizId) =>
        await (await by.Get($"/quizzes/{quizId}/hosts").Expect(HttpStatusCode.OK)).Read<QuizHostDto[]>();

    private async Task<OrganizationRole?> RoleOfAsync(int orgId, int userId) =>
        (await (await api.Client(app: null).Get($"/organizations/{orgId}/members").Expect(HttpStatusCode.OK)).Read<PagedResult<MemberDto>>())
        .Items.Where(x => x.User.Id == userId).Select(x => (OrganizationRole?)x.Role).SingleOrDefault();

    private async Task<int[]> SearchAsync(string query) =>
        (await (await api.Client(app: null).Get($"/quizzes?{query}").Expect(HttpStatusCode.OK)).Read<PagedResult<QuizBriefDto>>())
        .Items.Select(x => x.Id).Order().ToArray();

    // ---------- quizzes

    [Fact]
    public async Task Creating_a_quiz_and_reading_it()
    {
        var org = await NewOrgAsync();
        var category = await TestData.CategoryAsync();
        var other = await TestData.CategoryAsync();
        var location = await TestData.LocationAsync();

        var response = await org.Owner.Client.Post("/quizzes", new CreateQuizRequest
        {
            OrganizationId = org.Id,
            Name = "  Pub kviz  ",
            CategoryIds = [category, other, category],
            LocationIds = [location, location]
        }).Expect(HttpStatusCode.Created);
        var created = await response.Read<QuizDto>();

        Assert.Equal($"/quizzes/{created.Id}", response.Headers.Location!.AbsolutePath);
        Assert.Equal(("Pub kviz", 1000, org.Id), (created.Name, created.Rating, created.Organization.Id));
        Assert.Equal([category, other], created.Categories.Select(x => x.Id).Order());
        Assert.Equal([location], created.Locations.Select(x => x.Id));
        Assert.Null(created.UpdatedAt);
        Assert.Null(created.UpdatedBy);

        var read = await GetAsync(created.Id);
        Assert.Equal((created.Id, created.Name, created.CreatedAt), (read.Id, read.Name, read.CreatedAt));

        await using var db = TestDatabase.CreateContext();
        Assert.Equal(org.Owner.Id, (await db.Quizzes.SingleAsync(x => x.Id == created.Id)).CreatedById);
    }

    [Fact]
    public async Task Quiz_names_are_unique_per_organization_and_free_again_once_deleted()
    {
        var org = await NewOrgAsync();
        var other = await NewOrgAsync();
        var name = $"Kviz {Unique.Name()}";
        var quiz = await CreateAsync(org.Owner.Client, await RequestAsync(org.Id, name));

        await org.Owner.Client.Post("/quizzes", await RequestAsync(org.Id, name.ToUpperInvariant()))
            .Expect(HttpStatusCode.Conflict, "name_taken");
        await CreateAsync(other.Owner.Client, await RequestAsync(other.Id, name));

        await org.Owner.Client.Delete($"/quizzes/{quiz.Id}").Expect(HttpStatusCode.NoContent);
        await CreateAsync(org.Owner.Client, await RequestAsync(org.Id, name));
    }

    [Fact]
    public async Task Owner_and_admins_create_quizzes_with_known_categories_and_locations()
    {
        var org = await NewOrgAsync();
        var first = await org.Owner.Client.NewQuizAsync(org.Id);
        var admin = await JoinAsync(org, OrganizationRole.Admin);
        var host = await JoinAsync(org, OrganizationRole.Host, Assign(first.Id));
        var outsider = await api.RegisterAsync(ClientApp.Organizer);

        await admin.Client.NewQuizAsync(org.Id);
        await host.Client.Post("/quizzes", await RequestAsync(org.Id)).Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await outsider.Client.Post("/quizzes", await RequestAsync(org.Id)).Expect(HttpStatusCode.Forbidden, "not_member");
        await org.Owner.Client.Post("/quizzes", await RequestAsync(999999999)).Expect(HttpStatusCode.NotFound);
        await (await api.RegisterAsync()).Client.Post("/quizzes", await RequestAsync(org.Id)).Expect(HttpStatusCode.Forbidden);

        var unknownCategory = await RequestAsync(org.Id);
        unknownCategory.CategoryIds = [999999999];
        await org.Owner.Client.Post("/quizzes", unknownCategory).Expect(HttpStatusCode.BadRequest, "unknown_category");

        var unknownLocation = await RequestAsync(org.Id);
        unknownLocation.LocationIds = [999999999];
        await org.Owner.Client.Post("/quizzes", unknownLocation).Expect(HttpStatusCode.BadRequest, "unknown_location");

        var noCategories = await RequestAsync(org.Id);
        noCategories.CategoryIds = [];
        await org.Owner.Client.Post("/quizzes", noCategories).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Updating_changes_name_categories_and_locations_and_keeps_the_history()
    {
        var org = await NewOrgAsync();
        var admin = await JoinAsync(org, OrganizationRole.Admin);
        var keep = await TestData.CategoryAsync();
        var drop = await TestData.CategoryAsync();
        var add = await TestData.CategoryAsync();
        var oldPlace = await TestData.LocationAsync();
        var newPlace = await TestData.LocationAsync();
        var quiz = await CreateAsync(org.Owner.Client, new CreateQuizRequest
        {
            OrganizationId = org.Id, Name = $"Kviz {Unique.Name()}", CategoryIds = [keep, drop], LocationIds = [oldPlace]
        });

        var updated = await (await admin.Client.Put($"/quizzes/{quiz.Id}", new QuizRequest
        {
            // the same name in another case is no conflict with itself
            Name = quiz.Name.ToUpperInvariant(), CategoryIds = [keep, add], LocationIds = [newPlace]
        }).Expect(HttpStatusCode.OK)).Read<QuizDto>();

        Assert.Equal(quiz.Name.ToUpperInvariant(), updated.Name);
        Assert.Equal(new[] { keep, add }.Order(), updated.Categories.Select(x => x.Id).Order());
        Assert.Equal([newPlace], updated.Locations.Select(x => x.Id));
        Assert.NotNull(updated.UpdatedAt);
        Assert.Equal(admin.Id, updated.UpdatedBy!.Id);

        await using var db = TestDatabase.CreateContext();
        var categories = await db.QuizCategoryLinks.IgnoreQueryFilters().Where(x => x.QuizId == quiz.Id).ToListAsync();
        Assert.Equal(3, categories.Count);
        var dropped = categories.Single(x => x.CategoryId == drop);
        Assert.Equal((true, admin.Id), (dropped.DeletedAt != null, dropped.DeletedById));
        Assert.Equal(2, await db.QuizLocations.IgnoreQueryFilters().CountAsync(x => x.QuizId == quiz.Id));
    }

    [Fact]
    public async Task Updates_that_are_refused()
    {
        var org = await NewOrgAsync();
        var quiz = await org.Owner.Client.NewQuizAsync(org.Id);
        var other = await org.Owner.Client.NewQuizAsync(org.Id);
        var host = await JoinAsync(org, OrganizationRole.Host, Assign(quiz.Id, true, true, true));
        var request = new QuizRequest
        {
            Name = other.Name, CategoryIds = [await TestData.CategoryAsync()], LocationIds = [await TestData.LocationAsync()]
        };

        await org.Owner.Client.Put($"/quizzes/{quiz.Id}", request).Expect(HttpStatusCode.Conflict, "name_taken");
        request.Name = "Host's name";
        await host.Client.Put($"/quizzes/{quiz.Id}", request).Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await org.Owner.Client.Put("/quizzes/999999999", request).Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Search_by_name_organization_and_category_with_its_subcategories()
    {
        var tag = Unique.Name()[..10];
        var org = await NewOrgAsync();
        var other = await NewOrgAsync();
        var parent = await TestData.CategoryAsync();
        var child = await TestData.CategoryAsync(parent);
        var grandchild = await TestData.CategoryAsync(child);

        var deep = await CreateAsync(org.Owner.Client, await RequestAsync(org.Id, $"Čudni kviz {tag}", grandchild));
        var top = await CreateAsync(other.Owner.Client, await RequestAsync(other.Id, $"Kviz {tag}", parent));
        var both = new[] { deep.Id, top.Id }.Order().ToArray();

        Assert.Equal([deep.Id], await SearchAsync($"search=CUDNI%20{tag}"));
        Assert.Equal(both, await SearchAsync($"search={tag}"));
        Assert.Equal([top.Id], await SearchAsync($"search={tag}&organizationId={other.Id}"));
        Assert.Equal(both, await SearchAsync($"categoryId={parent}"));
        Assert.Equal([deep.Id], await SearchAsync($"categoryId={child}"));
        Assert.Single(await SearchAsync("pageSize=1"));

        var brief = (await (await api.Client(app: null).Get($"/quizzes?search=CUDNI%20{tag}")).Read<PagedResult<QuizBriefDto>>()).Items.Single();
        Assert.Equal((org.Id, 1000), (brief.Organization.Id, brief.Rating));
    }

    [Fact]
    public async Task Unknown_quiz_is_404()
    {
        var org = await NewOrgAsync();
        var owner = org.Owner.Client;

        await api.Client(app: null).Get("/quizzes/999999999").Expect(HttpStatusCode.NotFound);
        await owner.Delete("/quizzes/999999999").Expect(HttpStatusCode.NotFound);
        await owner.Get("/quizzes/999999999/hosts").Expect(HttpStatusCode.NotFound);
        await owner.Put($"/quizzes/999999999/hosts/{org.Owner.Id}", new QuizPermissionsDto(true, true, true)).Expect(HttpStatusCode.NotFound);
        await owner.Delete($"/quizzes/999999999/hosts/{org.Owner.Id}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Mine_lists_what_each_member_may_do()
    {
        var org = await NewOrgAsync();
        var first = await org.Owner.Client.NewQuizAsync(org.Id);
        var second = await org.Owner.Client.NewQuizAsync(org.Id);
        var admin = await JoinAsync(org, OrganizationRole.Admin);
        var host = await JoinAsync(org, OrganizationRole.Host, Assign(first.Id, editions: true, applications: true));
        var outsider = await api.RegisterAsync(ClientApp.Organizer);
        var both = new[] { first.Id, second.Id }.Order();

        var owners = await MineAsync(org.Owner);
        Assert.Equal(both, owners.Select(x => x.Quiz.Id).Order());
        Assert.All(owners, x => Assert.Equal((OrganizationRole.Owner, QuizPermissionsDto.All), (x.Role, x.Permissions)));

        var admins = await MineAsync(admin);
        Assert.Equal(both, admins.Select(x => x.Quiz.Id).Order());
        Assert.All(admins, x => Assert.Equal((OrganizationRole.Admin, QuizPermissionsDto.All), (x.Role, x.Permissions)));

        var hosts = await MineAsync(host);
        Assert.Equal([first.Id], hosts.Select(x => x.Quiz.Id));
        Assert.Equal((OrganizationRole.Host, new QuizPermissionsDto(true, false, true), org.Id),
            (hosts[0].Role, hosts[0].Permissions, hosts[0].Quiz.Organization.Id));

        Assert.Empty(await MineAsync(outsider));
    }

    // ---------- hosts

    [Fact]
    public async Task Hosts_are_assigned_changed_and_listed()
    {
        var org = await NewOrgAsync();
        var first = await org.Owner.Client.NewQuizAsync(org.Id);
        var second = await org.Owner.Client.NewQuizAsync(org.Id);
        var admin = await JoinAsync(org, OrganizationRole.Admin);
        var host = await JoinAsync(org, OrganizationRole.Host, Assign(first.Id));
        var outsider = await api.RegisterAsync(ClientApp.Organizer);

        var assigned = await (await org.Owner.Client.Put($"/quizzes/{second.Id}/hosts/{host.Id}", new QuizPermissionsDto(false, true, false))
            .Expect(HttpStatusCode.OK)).Read<QuizHostDto>();
        Assert.Equal((host.Id, new QuizPermissionsDto(false, true, false)), (assigned.User.Id, assigned.Permissions));

        // an admin changes it; whatever is left out of the request is off
        var changed = await (await admin.Client.Put($"/quizzes/{second.Id}/hosts/{host.Id}", new { manageEditions = true })
            .Expect(HttpStatusCode.OK)).Read<QuizHostDto>();
        Assert.Equal(new QuizPermissionsDto(true, false, false), changed.Permissions);

        // members see the hosts, outsiders do not
        var listed = await HostsAsync(host.Client, second.Id);
        Assert.Equal([(host.Id, new QuizPermissionsDto(true, false, false))], listed.Select(x => (x.User.Id, x.Permissions)));
        await outsider.Client.Get($"/quizzes/{second.Id}/hosts").Expect(HttpStatusCode.Forbidden, "not_member");

        Assert.Equal(new[] { first.Id, second.Id }.Order(), (await MineAsync(host)).Select(x => x.Quiz.Id).Order());
    }

    [Fact]
    public async Task Only_hosts_of_the_organization_are_assigned_and_only_by_owner_or_admins()
    {
        var org = await NewOrgAsync();
        var quiz = await org.Owner.Client.NewQuizAsync(org.Id);
        var admin = await JoinAsync(org, OrganizationRole.Admin);
        var host = await JoinAsync(org, OrganizationRole.Host, Assign(quiz.Id));
        var otherHost = await JoinAsync(org, OrganizationRole.Host, Assign(quiz.Id));
        var outsider = await api.RegisterAsync(ClientApp.Organizer);
        var all = QuizPermissionsDto.All;

        await org.Owner.Client.Put($"/quizzes/{quiz.Id}/hosts/{admin.Id}", all).Expect(HttpStatusCode.BadRequest, "not_a_host");
        await org.Owner.Client.Put($"/quizzes/{quiz.Id}/hosts/{org.Owner.Id}", all).Expect(HttpStatusCode.BadRequest, "not_a_host");
        await org.Owner.Client.Put($"/quizzes/{quiz.Id}/hosts/{outsider.Id}", all).Expect(HttpStatusCode.NotFound);
        await host.Client.Put($"/quizzes/{quiz.Id}/hosts/{otherHost.Id}", all).Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await host.Client.Delete($"/quizzes/{quiz.Id}/hosts/{otherHost.Id}").Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await org.Owner.Client.Delete($"/quizzes/{quiz.Id}/hosts/{admin.Id}").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_host_without_quizzes_leaves_the_organization()
    {
        var org = await NewOrgAsync();
        var first = await org.Owner.Client.NewQuizAsync(org.Id);
        var second = await org.Owner.Client.NewQuizAsync(org.Id);
        var host = await JoinAsync(org, OrganizationRole.Host, Assign(first.Id), Assign(second.Id));

        await org.Owner.Client.Delete($"/quizzes/{first.Id}/hosts/{host.Id}").Expect(HttpStatusCode.NoContent);
        Assert.Equal(OrganizationRole.Host, await RoleOfAsync(org.Id, host.Id));

        await org.Owner.Client.Delete($"/quizzes/{second.Id}/hosts/{host.Id}").Expect(HttpStatusCode.NoContent);
        Assert.Null(await RoleOfAsync(org.Id, host.Id));
        await org.Owner.Client.Delete($"/quizzes/{second.Id}/hosts/{host.Id}").Expect(HttpStatusCode.NotFound);

        // and can be invited again
        await InviteAsync(org, host.Id, OrganizationRole.Host, Assign(first.Id));
    }

    [Fact]
    public async Task Deleting_a_quiz_takes_its_hosts_off_and_hosts_left_without_quizzes_leave()
    {
        var org = await NewOrgAsync();
        var first = await org.Owner.Client.NewQuizAsync(org.Id);
        var second = await org.Owner.Client.NewQuizAsync(org.Id);
        var admin = await JoinAsync(org, OrganizationRole.Admin);
        var onlyFirst = await JoinAsync(org, OrganizationRole.Host, Assign(first.Id, true, true, true));
        var both = await JoinAsync(org, OrganizationRole.Host, Assign(first.Id), Assign(second.Id));

        await onlyFirst.Client.Delete($"/quizzes/{first.Id}").Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await admin.Client.Delete($"/quizzes/{first.Id}").Expect(HttpStatusCode.NoContent);

        await api.Client(app: null).Get($"/quizzes/{first.Id}").Expect(HttpStatusCode.NotFound);
        Assert.Null(await RoleOfAsync(org.Id, onlyFirst.Id));
        Assert.Equal(OrganizationRole.Host, await RoleOfAsync(org.Id, both.Id));
        Assert.Equal([both.Id], (await HostsAsync(org.Owner.Client, second.Id)).Select(x => x.User.Id));

        await using var db = TestDatabase.CreateContext();
        var stored = await db.Quizzes.IgnoreQueryFilters().SingleAsync(x => x.Id == first.Id);
        Assert.Equal(admin.Id, stored.DeletedById);
        Assert.All(await db.QuizHosts.IgnoreQueryFilters().Where(x => x.QuizId == first.Id).ToListAsync(), x => Assert.NotNull(x.DeletedAt));
    }

    [Fact]
    public async Task A_new_admin_drops_their_assignments_and_may_do_everything()
    {
        var org = await NewOrgAsync();
        var quiz = await org.Owner.Client.NewQuizAsync(org.Id);
        var host = await JoinAsync(org, OrganizationRole.Host, Assign(quiz.Id));

        await org.Owner.Client.Put($"/organizations/{org.Id}/members/{host.Id}", new ChangeRoleRequest { Role = OrganizationRole.Admin })
            .Expect(HttpStatusCode.NoContent);

        Assert.Empty(await HostsAsync(org.Owner.Client, quiz.Id));
        var mine = Assert.Single(await MineAsync(host));
        Assert.Equal((OrganizationRole.Admin, QuizPermissionsDto.All), (mine.Role, mine.Permissions));
    }

    [Fact]
    public async Task A_deleted_account_stops_hosting()
    {
        var org = await NewOrgAsync();
        var quiz = await org.Owner.Client.NewQuizAsync(org.Id);
        var host = await JoinAsync(org, OrganizationRole.Host, Assign(quiz.Id));

        await host.Client.Post("/users/me/delete", new DeleteAccountRequest { Password = TestUsers.Password })
            .Expect(HttpStatusCode.NoContent);

        Assert.Empty(await HostsAsync(org.Owner.Client, quiz.Id));
    }

    // ---------- invitations with quizzes

    [Fact]
    public async Task Invited_hosts_get_their_quizzes_on_accepting()
    {
        var org = await NewOrgAsync();
        var first = await org.Owner.Client.NewQuizAsync(org.Id);
        var second = await org.Owner.Client.NewQuizAsync(org.Id);
        var user = await api.RegisterAsync(ClientApp.Organizer);

        var invitation = await InviteAsync(org, user.Id, OrganizationRole.Host, Assign(first.Id, questions: true), Assign(second.Id));
        Assert.Equal(
            new[] { (first.Id, first.Name, new QuizPermissionsDto(false, true, false)), (second.Id, second.Name, new QuizPermissionsDto(false, false, false)) }
                .OrderBy(x => x.Item1),
            invitation.Quizzes.Select(x => (x.QuizId, x.QuizName, x.Permissions)).OrderBy(x => x.Item1));

        await user.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);

        var mine = (await MineAsync(user)).ToDictionary(x => x.Quiz.Id, x => x.Permissions);
        Assert.Equal(new QuizPermissionsDto(false, true, false), mine[first.Id]);
        Assert.Equal(new QuizPermissionsDto(false, false, false), mine[second.Id]);
    }

    [Fact]
    public async Task An_invitation_whose_quizzes_are_all_gone_is_outdated()
    {
        var org = await NewOrgAsync();
        var quiz = await org.Owner.Client.NewQuizAsync(org.Id);
        var user = await api.RegisterAsync(ClientApp.Organizer);
        var invitation = await InviteAsync(org, user.Id, OrganizationRole.Host, Assign(quiz.Id));

        await org.Owner.Client.Delete($"/quizzes/{quiz.Id}").Expect(HttpStatusCode.NoContent);

        Assert.Empty(Assert.Single(await (await user.Client.Get("/invitations")).Read<InvitationDto[]>()).Quizzes);
        await user.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.Conflict, "invitation_outdated");
        await user.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NotFound);
        Assert.Null(await RoleOfAsync(org.Id, user.Id));

        await using var db = TestDatabase.CreateContext();
        Assert.Equal(InvitationStatus.Cancelled, (await db.OrganizationInvitations.SingleAsync(x => x.Id == invitation.Id)).Status);
    }

    [Fact]
    public async Task Hosts_are_invited_to_quizzes_and_admins_to_none()
    {
        var org = await NewOrgAsync();
        var quiz = await org.Owner.Client.NewQuizAsync(org.Id);
        var user = await api.RegisterAsync(ClientApp.Organizer);
        var path = $"/organizations/{org.Id}/invitations";

        await org.Owner.Client.Post(path, new InviteMemberRequest { UserId = user.Id, Role = OrganizationRole.Host })
            .Expect(HttpStatusCode.BadRequest, "quizzes_required");
        await org.Owner.Client.Post(path, new InviteMemberRequest { UserId = user.Id, Role = OrganizationRole.Admin, Quizzes = [Assign(quiz.Id)] })
            .Expect(HttpStatusCode.BadRequest, "quizzes_for_hosts_only");
    }

    // ---------- locations

    [Fact]
    public async Task A_deleted_location_is_taken_off_quizzes_but_kept()
    {
        var org = await NewOrgAsync();
        var gone = await TestData.LocationAsync();
        var stays = await TestData.LocationAsync();
        var quiz = await CreateAsync(org.Owner.Client, new CreateQuizRequest
        {
            OrganizationId = org.Id, Name = $"Kviz {Unique.Name()}", CategoryIds = [await TestData.CategoryAsync()], LocationIds = [gone, stays]
        });
        var admin = await api.AdminAsync();

        await admin.Delete($"/locations/{gone}").Expect(HttpStatusCode.NoContent);

        Assert.Equal([stays], (await GetAsync(quiz.Id)).Locations.Select(x => x.Id));
        await using var db = TestDatabase.CreateContext();
        Assert.NotNull((await db.Locations.IgnoreQueryFilters().SingleAsync(x => x.Id == gone)).DeletedAt);
        var request = await RequestAsync(org.Id);
        request.LocationIds = [gone];
        await org.Owner.Client.Post("/quizzes", request).Expect(HttpStatusCode.BadRequest, "unknown_location");
    }
}
