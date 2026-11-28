using System.Net;
using Microsoft.EntityFrameworkCore;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Data.Entities;
using PubBackend.Dtos;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Organizations;

public class OrganizationsTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    // every organization gets a quiz, so hosts can be invited to it
    private sealed record Org(int Id, TestUser Owner, int QuizId);

    private async Task<Org> NewOrgAsync(PubApiFactory? on = null)
    {
        var factory = on ?? api;
        var owner = await factory.RegisterAsync(ClientApp.Organizer);
        var created = await (await owner.Client.Post("/organizations", new OrganizationNameRequest { Name = $"Org {Unique.Name()}" })
            .Expect(HttpStatusCode.Created)).Read<OrganizationDto>();
        var quiz = await owner.Client.NewQuizAsync(created.Id);
        return new Org(created.Id, owner, quiz.Id);
    }

    // a new user who was invited with the role and accepted
    private async Task<TestUser> MemberAsync(Org org, OrganizationRole role, PubApiFactory? on = null)
    {
        var factory = on ?? api;
        var user = await factory.RegisterAsync(ClientApp.Organizer);
        var invitation = await InviteAsync(org.Owner.Client, org, user.Id, role);
        await user.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);
        return user;
    }

    // a host is invited to the organization's quiz
    private static async Task<InvitationDto> InviteAsync(ApiClient by, Org org, int userId, OrganizationRole role) =>
        await (await by.Post($"/organizations/{org.Id}/invitations", new InviteMemberRequest
        {
            UserId = userId,
            Role = role,
            Quizzes = role == OrganizationRole.Host ? [new QuizAssignmentRequest { QuizId = org.QuizId }] : []
        }).Expect(HttpStatusCode.Created)).Read<InvitationDto>();

    private static List<QuizAssignmentRequest> QuizOf(Org org) => [new QuizAssignmentRequest { QuizId = org.QuizId }];

    private async Task<MemberDto[]> MembersAsync(int orgId) =>
        (await (await api.Client(app: null).Get($"/organizations/{orgId}/members").Expect(HttpStatusCode.OK))
            .Read<PagedResult<MemberDto>>()).Items.ToArray();

    private async Task<OrganizationRole?> RoleOfAsync(int orgId, int userId) =>
        (await MembersAsync(orgId)).Where(x => x.User.Id == userId).Select(x => (OrganizationRole?)x.Role).SingleOrDefault();

    // ---------- organizations

    [Fact]
    public async Task Creating_an_organization_makes_you_its_owner()
    {
        var user = await api.RegisterAsync(ClientApp.Organizer);
        var name = $"Kviz klub {Unique.Name()}";

        var response = await user.Client.Post("/organizations", new OrganizationNameRequest { Name = $"  {name} " })
            .Expect(HttpStatusCode.Created);
        var created = await response.Read<OrganizationDto>();

        Assert.Equal($"/organizations/{created.Id}", response.Headers.Location!.AbsolutePath);
        Assert.Equal(name, created.Name);
        Assert.Equal(user.Id, created.Owner.Id);
        Assert.Equal(1, created.MemberCount);

        var mine = await (await user.Client.Get("/organizations/mine").Expect(HttpStatusCode.OK)).Read<MyOrganizationDto[]>();
        Assert.Equal([new MyOrganizationDto(created.Id, name, null, OrganizationRole.Owner)], mine);

        var publicView = await (await api.Client(app: null).Get($"/organizations/{created.Id}").Expect(HttpStatusCode.OK))
            .Read<OrganizationDto>();
        Assert.Equal(created, publicView);
    }

    [Fact]
    public async Task A_user_owns_one_organization()
    {
        var org = await NewOrgAsync();
        await org.Owner.Client.Post("/organizations", new OrganizationNameRequest { Name = $"Second {Unique.Name()}" })
            .Expect(HttpStatusCode.Conflict, "already_owner");
    }

    [Fact]
    public async Task Organization_names_are_unique_in_any_case()
    {
        var name = $"Pub Kviz {Unique.Name()}";
        await (await api.RegisterAsync(ClientApp.Organizer)).Client.Post("/organizations", new OrganizationNameRequest { Name = name })
            .Expect(HttpStatusCode.Created);

        await (await api.RegisterAsync(ClientApp.Organizer)).Client
            .Post("/organizations", new OrganizationNameRequest { Name = name.ToUpperInvariant() })
            .Expect(HttpStatusCode.Conflict, "name_taken");
    }

    [Fact]
    public async Task Creating_is_for_the_organizer_app_and_needs_a_name()
    {
        await (await api.RegisterAsync()).Client.Post("/organizations", new OrganizationNameRequest { Name = "Attendee org" })
            .Expect(HttpStatusCode.Forbidden);
        await (await api.RegisterAsync(ClientApp.Organizer)).Client.Post("/organizations", new OrganizationNameRequest { Name = "x" })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Search_ignores_case_and_diacritics()
    {
        var tag = Unique.Name()[..10];
        var org = await NewOrgAsync();
        await org.Owner.Client.Put($"/organizations/{org.Id}", new OrganizationNameRequest { Name = $"Čvarak {tag}" })
            .Expect(HttpStatusCode.OK);

        var found = await (await api.Client(app: null).Get($"/organizations?search=CVARAK%20{tag}").Expect(HttpStatusCode.OK))
            .Read<PagedResult<OrganizationDto>>();
        Assert.Equal([org.Id], found.Items.Select(x => x.Id));

        var all = await (await api.Client(app: null).Get("/organizations?pageSize=1").Expect(HttpStatusCode.OK))
            .Read<PagedResult<OrganizationDto>>();
        Assert.Single(all.Items);
    }

    [Fact]
    public async Task Unknown_organization_is_404()
    {
        await api.Client(app: null).Get("/organizations/999999999").Expect(HttpStatusCode.NotFound);
        await api.Client(app: null).Get("/organizations/999999999/members").Expect(HttpStatusCode.NotFound);
        var user = await api.RegisterAsync(ClientApp.Organizer);
        await user.Client.Put("/organizations/999999999", new OrganizationNameRequest { Name = "Whatever" })
            .Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Owner_and_admins_rename_hosts_and_outsiders_do_not()
    {
        var org = await NewOrgAsync();
        var admin = await MemberAsync(org, OrganizationRole.Admin);
        var host = await MemberAsync(org, OrganizationRole.Host);
        var outsider = await api.RegisterAsync(ClientApp.Organizer);

        var renamed = await (await admin.Client.Put($"/organizations/{org.Id}", new OrganizationNameRequest { Name = $"Renamed {Unique.Name()}" })
            .Expect(HttpStatusCode.OK)).Read<OrganizationDto>();
        // the same name in another case is no conflict with itself
        await org.Owner.Client.Put($"/organizations/{org.Id}", new OrganizationNameRequest { Name = renamed.Name.ToUpperInvariant() })
            .Expect(HttpStatusCode.OK);

        await host.Client.Put($"/organizations/{org.Id}", new OrganizationNameRequest { Name = "Host name" })
            .Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await outsider.Client.Put($"/organizations/{org.Id}", new OrganizationNameRequest { Name = "Outsider name" })
            .Expect(HttpStatusCode.Forbidden, "not_member");
    }

    [Fact]
    public async Task Renaming_to_another_organizations_name_is_409()
    {
        var first = await NewOrgAsync();
        var second = await NewOrgAsync();
        var firstName = (await (await api.Client().Get($"/organizations/{first.Id}")).Read<OrganizationDto>()).Name;

        await second.Owner.Client.Put($"/organizations/{second.Id}", new OrganizationNameRequest { Name = firstName })
            .Expect(HttpStatusCode.Conflict, "name_taken");
    }

    [Fact]
    public async Task Only_the_owner_deletes_once_the_quizzes_are_gone_and_it_all_stays_as_history()
    {
        var org = await NewOrgAsync();
        var admin = await MemberAsync(org, OrganizationRole.Admin);
        var invited = await api.RegisterAsync(ClientApp.Organizer);
        var invitation = await InviteAsync(org.Owner.Client, org, invited.Id, OrganizationRole.Admin);
        var name = (await (await api.Client().Get($"/organizations/{org.Id}")).Read<OrganizationDto>()).Name;

        await admin.Client.Delete($"/organizations/{org.Id}").Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await org.Owner.Client.Delete($"/organizations/{org.Id}").Expect(HttpStatusCode.Conflict, "organization_has_quizzes");
        await org.Owner.Client.Delete($"/quizzes/{org.QuizId}").Expect(HttpStatusCode.NoContent);
        await org.Owner.Client.Delete($"/organizations/{org.Id}").Expect(HttpStatusCode.NoContent);

        await api.Client().Get($"/organizations/{org.Id}").Expect(HttpStatusCode.NotFound);
        Assert.Empty(await (await admin.Client.Get("/organizations/mine")).Read<MyOrganizationDto[]>());
        Assert.Empty(await (await invited.Client.Get("/invitations")).Read<InvitationDto[]>());

        // nothing was removed, only marked
        await using (var db = TestDatabase.CreateContext())
        {
            var stored = await db.Organizations.IgnoreQueryFilters().SingleAsync(x => x.Id == org.Id);
            Assert.NotNull(stored.DeletedAt);
            Assert.Equal(org.Owner.Id, stored.DeletedById);
            var members = await db.OrganizationMembers.IgnoreQueryFilters().Where(x => x.OrganizationId == org.Id).ToListAsync();
            Assert.Equal(2, members.Count);
            Assert.All(members, x => Assert.NotNull(x.DeletedAt));
            Assert.Equal(InvitationStatus.Cancelled,
                (await db.OrganizationInvitations.IgnoreQueryFilters().SingleAsync(x => x.Id == invitation.Id)).Status);
        }

        // the name is free again, and the old owner may own a new organization
        await org.Owner.Client.Post("/organizations", new OrganizationNameRequest { Name = name }).Expect(HttpStatusCode.Created);
    }

    // ---------- members

    [Fact]
    public async Task Members_are_public_owner_first_without_emails()
    {
        var org = await NewOrgAsync();
        var host = await MemberAsync(org, OrganizationRole.Host);
        var admin = await MemberAsync(org, OrganizationRole.Admin);

        var members = await MembersAsync(org.Id);
        Assert.Equal([org.Owner.Id, admin.Id, host.Id], members.Select(x => x.User.Id));
        Assert.Equal([OrganizationRole.Owner, OrganizationRole.Admin, OrganizationRole.Host], members.Select(x => x.Role));

        var text = await (await api.Client(app: null).Get($"/organizations/{org.Id}/members")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(host.Email, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_owner_changes_roles()
    {
        var org = await NewOrgAsync();
        var host = await MemberAsync(org, OrganizationRole.Host);

        await org.Owner.Client.Put($"/organizations/{org.Id}/members/{host.Id}", new ChangeRoleRequest { Role = OrganizationRole.Admin })
            .Expect(HttpStatusCode.NoContent);
        Assert.Equal(OrganizationRole.Admin, await RoleOfAsync(org.Id, host.Id));

        await org.Owner.Client.Put($"/organizations/{org.Id}/members/{host.Id}",
                new ChangeRoleRequest { Role = OrganizationRole.Host, Quizzes = QuizOf(org) })
            .Expect(HttpStatusCode.NoContent);
        Assert.Equal(OrganizationRole.Host, await RoleOfAsync(org.Id, host.Id));
    }

    [Fact]
    public async Task Role_changes_that_are_not_allowed()
    {
        var org = await NewOrgAsync();
        var admin = await MemberAsync(org, OrganizationRole.Admin);
        var host = await MemberAsync(org, OrganizationRole.Host);
        var owner = org.Owner.Client;

        await owner.Put($"/organizations/{org.Id}/members/{host.Id}", new ChangeRoleRequest { Role = OrganizationRole.Owner })
            .Expect(HttpStatusCode.BadRequest, "invalid_role");
        await owner.Put($"/organizations/{org.Id}/members/{org.Owner.Id}", new ChangeRoleRequest { Role = OrganizationRole.Host })
            .Expect(HttpStatusCode.BadRequest, "owner_role");
        await owner.Put($"/organizations/{org.Id}/members/999999999", new ChangeRoleRequest { Role = OrganizationRole.Host })
            .Expect(HttpStatusCode.NotFound);
        await admin.Client.Put($"/organizations/{org.Id}/members/{host.Id}", new ChangeRoleRequest { Role = OrganizationRole.Admin })
            .Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await owner.Put($"/organizations/{org.Id}/members/{host.Id}", new { })
            .Expect(HttpStatusCode.BadRequest);

        await owner.Put($"/organizations/{org.Id}/members/{host.Id}", new ChangeRoleRequest { Role = OrganizationRole.Host, Quizzes = QuizOf(org) })
            .Expect(HttpStatusCode.BadRequest, "role_unchanged");
        await owner.Put($"/organizations/{org.Id}/members/{admin.Id}", new ChangeRoleRequest { Role = OrganizationRole.Host })
            .Expect(HttpStatusCode.BadRequest, "quizzes_required");
        await owner.Put($"/organizations/{org.Id}/members/{host.Id}", new ChangeRoleRequest { Role = OrganizationRole.Admin, Quizzes = QuizOf(org) })
            .Expect(HttpStatusCode.BadRequest, "quizzes_for_hosts_only");
        await owner.Put($"/organizations/{org.Id}/members/{admin.Id}",
                new ChangeRoleRequest { Role = OrganizationRole.Host, Quizzes = [.. QuizOf(org), .. QuizOf(org)] })
            .Expect(HttpStatusCode.BadRequest, "duplicate_quiz");
        var otherOrg = await NewOrgAsync();
        await owner.Put($"/organizations/{org.Id}/members/{admin.Id}", new ChangeRoleRequest { Role = OrganizationRole.Host, Quizzes = QuizOf(otherOrg) })
            .Expect(HttpStatusCode.BadRequest, "unknown_quiz");
        Assert.Equal(OrganizationRole.Admin, await RoleOfAsync(org.Id, admin.Id));
    }

    [Fact]
    public async Task Members_leave_and_are_removed_by_those_above_them()
    {
        var org = await NewOrgAsync();
        var leaver = await MemberAsync(org, OrganizationRole.Host);
        var admin = await MemberAsync(org, OrganizationRole.Admin);
        var hostRemovedByAdmin = await MemberAsync(org, OrganizationRole.Host);
        var adminRemovedByOwner = await MemberAsync(org, OrganizationRole.Admin);

        await leaver.Client.Delete($"/organizations/{org.Id}/members/{leaver.Id}").Expect(HttpStatusCode.NoContent);

        // joining again is a new membership; the old one stays as history
        var invitation = await InviteAsync(org.Owner.Client, org, leaver.Id, OrganizationRole.Admin);
        await leaver.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);
        await leaver.Client.Delete($"/organizations/{org.Id}/members/{leaver.Id}").Expect(HttpStatusCode.NoContent);
        await using (var db = TestDatabase.CreateContext())
            Assert.Equal(2, await db.OrganizationMembers.IgnoreQueryFilters().CountAsync(x => x.OrganizationId == org.Id && x.UserId == leaver.Id));
        await admin.Client.Delete($"/organizations/{org.Id}/members/{hostRemovedByAdmin.Id}").Expect(HttpStatusCode.NoContent);
        await org.Owner.Client.Delete($"/organizations/{org.Id}/members/{adminRemovedByOwner.Id}").Expect(HttpStatusCode.NoContent);

        Assert.Equal([org.Owner.Id, admin.Id], (await MembersAsync(org.Id)).Select(x => x.User.Id));
    }

    [Fact]
    public async Task Removals_that_are_not_allowed()
    {
        var org = await NewOrgAsync();
        var admin = await MemberAsync(org, OrganizationRole.Admin);
        var otherAdmin = await MemberAsync(org, OrganizationRole.Admin);
        var host = await MemberAsync(org, OrganizationRole.Host);
        var otherHost = await MemberAsync(org, OrganizationRole.Host);

        await admin.Client.Delete($"/organizations/{org.Id}/members/{otherAdmin.Id}").Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await host.Client.Delete($"/organizations/{org.Id}/members/{otherHost.Id}").Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await org.Owner.Client.Delete($"/organizations/{org.Id}/members/{org.Owner.Id}").Expect(HttpStatusCode.BadRequest, "owner_cannot_leave");
        await admin.Client.Delete($"/organizations/{org.Id}/members/{org.Owner.Id}").Expect(HttpStatusCode.BadRequest, "owner_cannot_leave");
        await org.Owner.Client.Delete($"/organizations/{org.Id}/members/999999999").Expect(HttpStatusCode.NotFound);
    }

    // ---------- ownership

    [Fact]
    public async Task Ownership_goes_to_an_admin_and_the_old_owner_becomes_admin()
    {
        var org = await NewOrgAsync();
        var admin = await MemberAsync(org, OrganizationRole.Admin);

        await org.Owner.Client.Post($"/organizations/{org.Id}/transfer", new TransferOwnershipRequest { UserId = admin.Id })
            .Expect(HttpStatusCode.NoContent);

        Assert.Equal(OrganizationRole.Owner, await RoleOfAsync(org.Id, admin.Id));
        Assert.Equal(OrganizationRole.Admin, await RoleOfAsync(org.Id, org.Owner.Id));
        Assert.Equal(admin.Id, (await (await api.Client().Get($"/organizations/{org.Id}")).Read<OrganizationDto>()).Owner.Id);

        // the old owner may now own a new organization
        await org.Owner.Client.Post("/organizations", new OrganizationNameRequest { Name = $"New {Unique.Name()}" })
            .Expect(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Transfers_that_are_not_allowed()
    {
        var org = await NewOrgAsync();
        var admin = await MemberAsync(org, OrganizationRole.Admin);
        var host = await MemberAsync(org, OrganizationRole.Host);
        var otherOrg = await NewOrgAsync();
        var adminOwningAnother = await api.RegisterAsync(ClientApp.Organizer);
        await adminOwningAnother.Client.Post("/organizations", new OrganizationNameRequest { Name = $"Own {Unique.Name()}" })
            .Expect(HttpStatusCode.Created);
        var invitation = await InviteAsync(org.Owner.Client, org, adminOwningAnother.Id, OrganizationRole.Admin);
        await adminOwningAnother.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);
        var owner = org.Owner.Client;

        await owner.Post($"/organizations/{org.Id}/transfer", new TransferOwnershipRequest { UserId = host.Id })
            .Expect(HttpStatusCode.BadRequest, "transfer_to_admin_only");
        await owner.Post($"/organizations/{org.Id}/transfer", new TransferOwnershipRequest { UserId = adminOwningAnother.Id })
            .Expect(HttpStatusCode.Conflict, "already_owner");
        await owner.Post($"/organizations/{org.Id}/transfer", new TransferOwnershipRequest { UserId = otherOrg.Owner.Id })
            .Expect(HttpStatusCode.NotFound);
        await admin.Client.Post($"/organizations/{org.Id}/transfer", new TransferOwnershipRequest { UserId = admin.Id })
            .Expect(HttpStatusCode.Forbidden, "insufficient_role");
    }

    // ---------- invitations

    [Fact]
    public async Task An_invitation_is_listed_for_both_sides_and_accepting_makes_a_member()
    {
        var org = await NewOrgAsync();
        var user = await api.RegisterAsync(ClientApp.Organizer);

        var invitation = await InviteAsync(org.Owner.Client, org, user.Id, OrganizationRole.Admin);
        Assert.Equal((org.Id, user.Id, org.Owner.Id, OrganizationRole.Admin, InvitationStatus.Pending),
            (invitation.OrganizationId, invitation.User.Id, invitation.InvitedBy!.Id, invitation.Role, invitation.Status));
        Assert.Equal(TimeSpan.FromDays(14), invitation.ExpiresAt - invitation.CreatedAt);

        var open = await (await org.Owner.Client.Get($"/organizations/{org.Id}/invitations").Expect(HttpStatusCode.OK)).Read<InvitationDto[]>();
        Assert.Equal([invitation.Id], open.Select(x => x.Id));
        var mine = await (await user.Client.Get("/invitations").Expect(HttpStatusCode.OK)).Read<InvitationDto[]>();
        Assert.Equal([invitation.Id], mine.Select(x => x.Id));

        await user.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);

        Assert.Equal(OrganizationRole.Admin, await RoleOfAsync(org.Id, user.Id));
        Assert.Empty(await (await user.Client.Get("/invitations")).Read<InvitationDto[]>());
        Assert.Empty(await (await org.Owner.Client.Get($"/organizations/{org.Id}/invitations")).Read<InvitationDto[]>());
        // answered once is answered
        await user.Client.Post($"/invitations/{invitation.Id}/decline").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Declining_leaves_you_out_and_you_can_be_invited_again()
    {
        var org = await NewOrgAsync();
        var user = await api.RegisterAsync(ClientApp.Organizer);
        var invitation = await InviteAsync(org.Owner.Client, org, user.Id, OrganizationRole.Host);

        await user.Client.Post($"/invitations/{invitation.Id}/decline").Expect(HttpStatusCode.NoContent);

        Assert.Null(await RoleOfAsync(org.Id, user.Id));
        await using (var db = TestDatabase.CreateContext())
        {
            var stored = await db.OrganizationInvitations.SingleAsync(x => x.Id == invitation.Id);
            Assert.Equal(InvitationStatus.Declined, stored.Status);
            Assert.NotNull(stored.RespondedAt);
        }

        await InviteAsync(org.Owner.Client, org, user.Id, OrganizationRole.Host);
    }

    [Fact]
    public async Task Admins_invite_hosts_but_not_admins_and_hosts_invite_nobody()
    {
        var org = await NewOrgAsync();
        var admin = await MemberAsync(org, OrganizationRole.Admin);
        var host = await MemberAsync(org, OrganizationRole.Host);
        var user = await api.RegisterAsync(ClientApp.Organizer);

        await admin.Client.Post($"/organizations/{org.Id}/invitations", new InviteMemberRequest { UserId = user.Id, Role = OrganizationRole.Admin })
            .Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await host.Client.Post($"/organizations/{org.Id}/invitations", new InviteMemberRequest { UserId = user.Id, Role = OrganizationRole.Host, Quizzes = QuizOf(org) })
            .Expect(HttpStatusCode.Forbidden, "insufficient_role");
        await host.Client.Get($"/organizations/{org.Id}/invitations").Expect(HttpStatusCode.Forbidden, "insufficient_role");

        await InviteAsync(admin.Client, org, user.Id, OrganizationRole.Host);
    }

    [Fact]
    public async Task Invitations_that_are_refused()
    {
        var org = await NewOrgAsync();
        var member = await MemberAsync(org, OrganizationRole.Host);
        var invited = await api.RegisterAsync(ClientApp.Organizer);
        await InviteAsync(org.Owner.Client, org, invited.Id, OrganizationRole.Host);
        var deleted = await TestUsers.InsertAsync(u => u.DeletedAt = DateTime.UtcNow);
        var owner = org.Owner.Client;

        await owner.Post($"/organizations/{org.Id}/invitations", new InviteMemberRequest { UserId = invited.Id, Role = OrganizationRole.Owner })
            .Expect(HttpStatusCode.BadRequest, "invalid_role");
        await owner.Post($"/organizations/{org.Id}/invitations", new InviteMemberRequest { UserId = 999999999, Role = OrganizationRole.Host, Quizzes = QuizOf(org) })
            .Expect(HttpStatusCode.NotFound);
        await owner.Post($"/organizations/{org.Id}/invitations", new InviteMemberRequest { UserId = deleted.Id, Role = OrganizationRole.Host, Quizzes = QuizOf(org) })
            .Expect(HttpStatusCode.NotFound);
        await owner.Post($"/organizations/{org.Id}/invitations", new InviteMemberRequest { UserId = member.Id, Role = OrganizationRole.Host, Quizzes = QuizOf(org) })
            .Expect(HttpStatusCode.Conflict, "already_member");
        await owner.Post($"/organizations/{org.Id}/invitations", new InviteMemberRequest { UserId = invited.Id, Role = OrganizationRole.Admin })
            .Expect(HttpStatusCode.Conflict, "already_invited");
        await owner.Post($"/organizations/{org.Id}/invitations", new InviteMemberRequest { Role = OrganizationRole.Host, Quizzes = QuizOf(org) })
            .Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cancelled_invitations_can_not_be_accepted()
    {
        var org = await NewOrgAsync();
        var admin = await MemberAsync(org, OrganizationRole.Admin);
        var user = await api.RegisterAsync(ClientApp.Organizer);
        var invitation = await InviteAsync(org.Owner.Client, org, user.Id, OrganizationRole.Host);

        await admin.Client.Delete($"/organizations/{org.Id}/invitations/{invitation.Id}").Expect(HttpStatusCode.NoContent);
        await admin.Client.Delete($"/organizations/{org.Id}/invitations/{invitation.Id}").Expect(HttpStatusCode.NotFound);

        Assert.Empty(await (await user.Client.Get("/invitations")).Read<InvitationDto[]>());
        await user.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_the_invited_user_answers()
    {
        var org = await NewOrgAsync();
        var user = await api.RegisterAsync(ClientApp.Organizer);
        var someoneElse = await api.RegisterAsync(ClientApp.Organizer);
        var invitation = await InviteAsync(org.Owner.Client, org, user.Id, OrganizationRole.Host);

        await someoneElse.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NotFound);
        Assert.Null(await RoleOfAsync(org.Id, someoneElse.Id));
    }

    [Fact]
    public async Task Invitations_expire_after_14_days()
    {
        await using var own = new PubApiFactory();
        var org = await NewOrgAsync(own);
        var user = await own.RegisterAsync(ClientApp.Organizer);
        var invitation = await InviteAsync(org.Owner.Client, org, user.Id, OrganizationRole.Host);
        var stale = await InviteAsync(org.Owner.Client, org, (await own.RegisterAsync(ClientApp.Organizer)).Id, OrganizationRole.Host);

        own.Time.Advance(TimeSpan.FromDays(14));

        // gone from the lists, refused when answered
        Assert.Empty(await (await user.Client.Get("/invitations")).Read<InvitationDto[]>());
        Assert.Empty(await (await org.Owner.Client.Get($"/organizations/{org.Id}/invitations")).Read<InvitationDto[]>());
        await user.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.BadRequest, "invitation_expired");
        await user.Client.Post($"/invitations/{invitation.Id}/accept").Expect(HttpStatusCode.NotFound);

        // and an expired one does not stand in the way of a new one
        var again = await InviteAsync(org.Owner.Client, org, stale.User.Id, OrganizationRole.Admin);
        await using var db = TestDatabase.CreateContext();
        Assert.Equal(InvitationStatus.Expired, (await db.OrganizationInvitations.SingleAsync(x => x.Id == stale.Id)).Status);
        Assert.Equal(InvitationStatus.Pending, (await db.OrganizationInvitations.SingleAsync(x => x.Id == again.Id)).Status);
    }

    // ---------- accounts

    [Fact]
    public async Task An_owner_can_not_delete_their_account()
    {
        var org = await NewOrgAsync();
        await org.Owner.Client.Post("/users/me/delete", new DeleteAccountRequest { Password = TestUsers.Password })
            .Expect(HttpStatusCode.Conflict, "owns_organization");
    }

    [Fact]
    public async Task A_deleted_account_leaves_its_organizations_and_invitations()
    {
        var org = await NewOrgAsync();
        var member = await MemberAsync(org, OrganizationRole.Host);
        var other = await NewOrgAsync();
        await InviteAsync(other.Owner.Client, other, member.Id, OrganizationRole.Host);

        await member.Client.Post("/users/me/delete", new DeleteAccountRequest { Password = TestUsers.Password })
            .Expect(HttpStatusCode.NoContent);

        Assert.Null(await RoleOfAsync(org.Id, member.Id));
        Assert.Empty(await (await other.Owner.Client.Get($"/organizations/{other.Id}/invitations")).Read<InvitationDto[]>());
    }
}
