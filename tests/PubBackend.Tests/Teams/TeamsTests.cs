using System.Net;
using Microsoft.EntityFrameworkCore;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Data.Entities;
using PubBackend.Dtos;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Teams;

public class TeamsTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    private sealed record TeamOf(int Id, TestUser Owner);

    private async Task<TeamOf> NewTeamAsync(PubApiFactory? on = null)
    {
        var owner = await (on ?? api).RegisterAsync();
        var created = await (await owner.Client.Post("/teams", new TeamNameRequest { Name = $"Team {Unique.Name()}" })
            .Expect(HttpStatusCode.Created)).Read<TeamDto>();
        return new TeamOf(created.Id, owner);
    }

    // a new user who was invited and accepted
    private async Task<TestUser> MemberAsync(TeamOf team)
    {
        var user = await api.RegisterAsync();
        var invitation = await InviteAsync(team, user.Id);
        await user.Client.Post($"/team-requests/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);
        return user;
    }

    private static async Task<TeamRequestDto> InviteAsync(TeamOf team, int userId) =>
        await (await team.Owner.Client.Post($"/teams/{team.Id}/invitations", new TeamUserRequest { UserId = userId })
            .Expect(HttpStatusCode.Created)).Read<TeamRequestDto>();

    private static async Task<TeamRequestDto> ApplyAsync(TestUser user, int teamId) =>
        await (await user.Client.Post($"/teams/{teamId}/applications").Expect(HttpStatusCode.Created)).Read<TeamRequestDto>();

    private async Task<TeamDto> GetAsync(int id) =>
        await (await api.Client(app: null).Get($"/teams/{id}").Expect(HttpStatusCode.OK)).Read<TeamDto>();

    private async Task<TeamMemberDto?> MemberOfAsync(int teamId, int userId) =>
        (await GetAsync(teamId)).Members.SingleOrDefault(x => x.User.Id == userId);

    private static async Task<TeamRequestDto[]> RequestsOfAsync(TeamOf team) =>
        await (await team.Owner.Client.Get($"/teams/{team.Id}/requests").Expect(HttpStatusCode.OK)).Read<TeamRequestDto[]>();

    private static async Task<TeamRequestDto[]> MyRequestsAsync(TestUser user) =>
        await (await user.Client.Get("/team-requests").Expect(HttpStatusCode.OK)).Read<TeamRequestDto[]>();

    // ---------- teams

    [Fact]
    public async Task Creating_a_team_makes_you_its_owner()
    {
        var user = await api.RegisterAsync();
        var name = $"Kvizoholičari {Unique.Name()}";

        var response = await user.Client.Post("/teams", new TeamNameRequest { Name = $"  {name} " }).Expect(HttpStatusCode.Created);
        var created = await response.Read<TeamDto>();

        Assert.Equal($"/teams/{created.Id}", response.Headers.Location!.AbsolutePath);
        Assert.Equal(name, created.Name);
        var owner = Assert.Single(created.Members);
        Assert.Equal((user.Id, TeamRole.Owner, true), (owner.User.Id, owner.Role, owner.CanApply));

        var mine = await (await user.Client.Get("/teams/mine").Expect(HttpStatusCode.OK)).Read<MyTeamDto[]>();
        Assert.Equal([new MyTeamDto(created.Id, name, null, TeamRole.Owner, true)], mine);
        Assert.Equal((created.Id, created.Name, created.CreatedAt), ((await GetAsync(created.Id)).Id, name, (await GetAsync(created.Id)).CreatedAt));

        await using var db = TestDatabase.CreateContext();
        Assert.Equal(user.Id, (await db.Teams.SingleAsync(x => x.Id == created.Id)).CreatedById);
    }

    [Fact]
    public async Task Names_may_repeat_but_a_user_owns_one_team()
    {
        var name = $"Isti {Unique.Name()}";
        var first = await api.RegisterAsync();
        var second = await api.RegisterAsync();

        await first.Client.Post("/teams", new TeamNameRequest { Name = name }).Expect(HttpStatusCode.Created);
        await second.Client.Post("/teams", new TeamNameRequest { Name = name }).Expect(HttpStatusCode.Created);
        await first.Client.Post("/teams", new TeamNameRequest { Name = "Another" }).Expect(HttpStatusCode.Conflict, "already_owner");

        await first.Client.Post("/teams", new TeamNameRequest { Name = "x" }).Expect(HttpStatusCode.BadRequest);
        await (await api.RegisterAsync(ClientApp.Organizer)).Client.Post("/teams", new TeamNameRequest { Name = "Organizers" })
            .Expect(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Search_ignores_case_and_diacritics()
    {
        var tag = Unique.Name()[..10];
        var team = await NewTeamAsync();
        await MemberAsync(team);
        await team.Owner.Client.Put($"/teams/{team.Id}", new TeamNameRequest { Name = $"Čvarci {tag}" }).Expect(HttpStatusCode.OK);

        var found = await (await api.Client(app: null).Get($"/teams?search=CVARCI%20{tag}").Expect(HttpStatusCode.OK))
            .Read<PagedResult<TeamBriefDto>>();
        Assert.Equal([new TeamBriefDto(team.Id, $"Čvarci {tag}", null, 2)], found.Items);

        Assert.Single((await (await api.Client(app: null).Get("/teams?pageSize=1")).Read<PagedResult<TeamBriefDto>>()).Items);
    }

    [Fact]
    public async Task Unknown_team_is_404()
    {
        var user = (await api.RegisterAsync()).Client;

        await api.Client(app: null).Get("/teams/999999999").Expect(HttpStatusCode.NotFound);
        await user.Put("/teams/999999999", new TeamNameRequest { Name = "Nothing" }).Expect(HttpStatusCode.NotFound);
        await user.Delete("/teams/999999999").Expect(HttpStatusCode.NotFound);
        await user.Post("/teams/999999999/applications").Expect(HttpStatusCode.NotFound);
        await user.Delete("/teams/999999999/members/1").Expect(HttpStatusCode.NotFound);
        await user.Get("/teams/999999999/join-link").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_the_owner_renames_and_deletes_and_a_deleted_team_is_kept()
    {
        var team = await NewTeamAsync();
        var member = await MemberAsync(team);
        var outsider = await api.RegisterAsync();
        var applicant = await api.RegisterAsync();
        var application = await ApplyAsync(applicant, team.Id);
        await team.Owner.Client.Post($"/teams/{team.Id}/join-link").Expect(HttpStatusCode.OK);
        var code = (await (await team.Owner.Client.Get($"/teams/{team.Id}/join-link")).Read<JoinLinkDto>()).Code!;

        await member.Client.Put($"/teams/{team.Id}", new TeamNameRequest { Name = "Member's" }).Expect(HttpStatusCode.Forbidden, "not_team_owner");
        await outsider.Client.Put($"/teams/{team.Id}", new TeamNameRequest { Name = "Outsider's" }).Expect(HttpStatusCode.Forbidden, "not_team_owner");
        var renamed = await (await team.Owner.Client.Put($"/teams/{team.Id}", new TeamNameRequest { Name = " Novo ime " })
            .Expect(HttpStatusCode.OK)).Read<TeamDto>();
        Assert.Equal("Novo ime", renamed.Name);

        await member.Client.Delete($"/teams/{team.Id}").Expect(HttpStatusCode.Forbidden, "not_team_owner");
        await team.Owner.Client.Delete($"/teams/{team.Id}").Expect(HttpStatusCode.NoContent);

        await api.Client(app: null).Get($"/teams/{team.Id}").Expect(HttpStatusCode.NotFound);
        Assert.Empty(await (await member.Client.Get("/teams/mine")).Read<MyTeamDto[]>());
        Assert.Empty(await MyRequestsAsync(applicant));
        await api.Client(app: null).Get($"/teams/join/{code}").Expect(HttpStatusCode.NotFound, "join_link_invalid");

        await using (var db = TestDatabase.CreateContext())
        {
            var stored = await db.Teams.IgnoreQueryFilters().SingleAsync(x => x.Id == team.Id);
            Assert.Equal((team.Owner.Id, (string?)null), (stored.DeletedById, stored.JoinCode));
            Assert.All(await db.TeamMembers.IgnoreQueryFilters().Where(x => x.TeamId == team.Id).ToListAsync(), x => Assert.NotNull(x.DeletedAt));
            Assert.Equal(InvitationStatus.Cancelled, (await db.TeamRequests.IgnoreQueryFilters().SingleAsync(x => x.Id == application.Id)).Status);
        }

        // the owner may start a new team
        await team.Owner.Client.Post("/teams", new TeamNameRequest { Name = "Fresh start" }).Expect(HttpStatusCode.Created);
    }

    // ---------- invitations and applications

    [Fact]
    public async Task An_invitation_is_listed_for_both_sides_and_accepting_makes_a_member()
    {
        var team = await NewTeamAsync();
        var user = await api.RegisterAsync();

        var invitation = await InviteAsync(team, user.Id);
        Assert.Equal((TeamRequestKind.Invitation, team.Id, user.Id, InvitationStatus.Pending),
            (invitation.Kind, invitation.TeamId, invitation.User.Id, invitation.Status));
        Assert.Equal(TimeSpan.FromDays(14), invitation.ExpiresAt - invitation.CreatedAt);
        Assert.Equal([invitation.Id], (await RequestsOfAsync(team)).Select(x => x.Id));
        Assert.Equal([invitation.Id], (await MyRequestsAsync(user)).Select(x => x.Id));

        await user.Client.Post($"/team-requests/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);

        Assert.Equal((TeamRole.Member, false), (await MemberOfAsync(team.Id, user.Id)) is { } m ? (m.Role, m.CanApply) : default);
        Assert.Empty(await RequestsOfAsync(team));
        await user.Client.Post($"/team-requests/{invitation.Id}/decline").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_owner_answers_applications()
    {
        var team = await NewTeamAsync();
        var member = await MemberAsync(team);
        var accepted = await api.RegisterAsync();
        var declined = await api.RegisterAsync();

        var first = await ApplyAsync(accepted, team.Id);
        var second = await ApplyAsync(declined, team.Id);
        Assert.Equal(TeamRequestKind.Application, first.Kind);
        Assert.Equal(new[] { first.Id, second.Id }.Order(), (await RequestsOfAsync(team)).Select(x => x.Id).Order());

        // only the owner answers, and an applicant can not accept themselves
        await member.Client.Post($"/team-requests/{first.Id}/accept").Expect(HttpStatusCode.NotFound);
        await accepted.Client.Post($"/team-requests/{first.Id}/accept").Expect(HttpStatusCode.NotFound);

        await team.Owner.Client.Post($"/team-requests/{first.Id}/accept").Expect(HttpStatusCode.NoContent);
        await team.Owner.Client.Post($"/team-requests/{second.Id}/decline").Expect(HttpStatusCode.NoContent);

        Assert.NotNull(await MemberOfAsync(team.Id, accepted.Id));
        Assert.Null(await MemberOfAsync(team.Id, declined.Id));
        // declined may apply again
        await ApplyAsync(declined, team.Id);
    }

    [Fact]
    public async Task When_both_sides_ask_the_user_joins()
    {
        var team = await NewTeamAsync();
        var applied = await api.RegisterAsync();
        var invited = await api.RegisterAsync();
        await ApplyAsync(applied, team.Id);
        await InviteAsync(team, invited.Id);

        var joined = await (await team.Owner.Client.Post($"/teams/{team.Id}/invitations", new TeamUserRequest { UserId = applied.Id })
            .Expect(HttpStatusCode.OK)).Read<TeamRequestDto>();
        Assert.Equal((TeamRequestKind.Application, InvitationStatus.Accepted), (joined.Kind, joined.Status));

        var alsoJoined = await (await invited.Client.Post($"/teams/{team.Id}/applications").Expect(HttpStatusCode.OK)).Read<TeamRequestDto>();
        Assert.Equal((TeamRequestKind.Invitation, InvitationStatus.Accepted), (alsoJoined.Kind, alsoJoined.Status));

        Assert.NotNull(await MemberOfAsync(team.Id, applied.Id));
        Assert.NotNull(await MemberOfAsync(team.Id, invited.Id));
    }

    [Fact]
    public async Task Requests_that_are_refused()
    {
        var team = await NewTeamAsync();
        var member = await MemberAsync(team);
        var invited = await api.RegisterAsync();
        var applicant = await api.RegisterAsync();
        await InviteAsync(team, invited.Id);
        await ApplyAsync(applicant, team.Id);
        var deleted = await TestUsers.InsertAsync(u => u.DeletedAt = DateTime.UtcNow);
        var owner = team.Owner.Client;
        var path = $"/teams/{team.Id}/invitations";

        await owner.Post(path, new TeamUserRequest { UserId = 999999999 }).Expect(HttpStatusCode.NotFound);
        await owner.Post(path, new TeamUserRequest { UserId = deleted.Id }).Expect(HttpStatusCode.NotFound);
        await owner.Post(path, new TeamUserRequest { UserId = member.Id }).Expect(HttpStatusCode.Conflict, "already_member");
        await owner.Post(path, new TeamUserRequest { UserId = invited.Id }).Expect(HttpStatusCode.Conflict, "already_invited");
        await owner.Post(path, new TeamUserRequest()).Expect(HttpStatusCode.BadRequest);
        await member.Client.Post(path, new TeamUserRequest { UserId = invited.Id }).Expect(HttpStatusCode.Forbidden, "not_team_owner");
        await member.Client.Get($"/teams/{team.Id}/requests").Expect(HttpStatusCode.Forbidden, "not_team_owner");

        await applicant.Client.Post($"/teams/{team.Id}/applications").Expect(HttpStatusCode.Conflict, "already_applied");
        await member.Client.Post($"/teams/{team.Id}/applications").Expect(HttpStatusCode.Conflict, "already_member");
    }

    [Fact]
    public async Task Invitations_are_taken_back_by_the_owner_and_applications_by_the_user()
    {
        var team = await NewTeamAsync();
        var invited = await api.RegisterAsync();
        var applicant = await api.RegisterAsync();
        var invitation = await InviteAsync(team, invited.Id);
        var application = await ApplyAsync(applicant, team.Id);

        // not the other side's to take back
        await invited.Client.Delete($"/team-requests/{invitation.Id}").Expect(HttpStatusCode.NotFound);
        await team.Owner.Client.Delete($"/team-requests/{application.Id}").Expect(HttpStatusCode.NotFound);

        await team.Owner.Client.Delete($"/team-requests/{invitation.Id}").Expect(HttpStatusCode.NoContent);
        await applicant.Client.Delete($"/team-requests/{application.Id}").Expect(HttpStatusCode.NoContent);
        await applicant.Client.Delete($"/team-requests/{application.Id}").Expect(HttpStatusCode.NotFound);

        Assert.Empty(await RequestsOfAsync(team));
        await invited.Client.Post($"/team-requests/{invitation.Id}/accept").Expect(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Requests_expire_after_14_days()
    {
        await using var own = new PubApiFactory();
        var team = await NewTeamAsync(own);
        var user = await own.RegisterAsync();
        var invitation = await InviteAsync(team, user.Id);
        var stale = await ApplyAsync(await own.RegisterAsync(), team.Id);

        own.Time.Advance(TimeSpan.FromDays(14));

        Assert.Empty(await MyRequestsAsync(user));
        Assert.Empty(await RequestsOfAsync(team));
        await user.Client.Post($"/team-requests/{invitation.Id}/accept").Expect(HttpStatusCode.BadRequest, "request_expired");
        await user.Client.Post($"/team-requests/{invitation.Id}/accept").Expect(HttpStatusCode.NotFound);

        // an expired one does not stand in the way of a new one
        var again = await InviteAsync(team, stale.User.Id);
        await using var db = TestDatabase.CreateContext();
        Assert.Equal(InvitationStatus.Expired, (await db.TeamRequests.SingleAsync(x => x.Id == stale.Id)).Status);
        Assert.Equal(InvitationStatus.Pending, (await db.TeamRequests.SingleAsync(x => x.Id == again.Id)).Status);
    }

    // ---------- members

    [Fact]
    public async Task The_owner_decides_who_may_sign_the_team_up()
    {
        var team = await NewTeamAsync();
        var member = await MemberAsync(team);
        var path = $"/teams/{team.Id}/members/{member.Id}";

        await team.Owner.Client.Put(path, new TeamMemberRequest { CanApply = true }).Expect(HttpStatusCode.NoContent);
        Assert.True((await MemberOfAsync(team.Id, member.Id))!.CanApply);
        await team.Owner.Client.Put(path, new TeamMemberRequest { CanApply = false }).Expect(HttpStatusCode.NoContent);
        Assert.False((await MemberOfAsync(team.Id, member.Id))!.CanApply);

        await team.Owner.Client.Put($"/teams/{team.Id}/members/{team.Owner.Id}", new TeamMemberRequest { CanApply = false })
            .Expect(HttpStatusCode.BadRequest, "owner_can_apply");
        await member.Client.Put(path, new TeamMemberRequest { CanApply = true }).Expect(HttpStatusCode.Forbidden, "not_team_owner");
        await team.Owner.Client.Put($"/teams/{team.Id}/members/999999999", new TeamMemberRequest { CanApply = true })
            .Expect(HttpStatusCode.NotFound);
        await team.Owner.Client.Put(path, new { }).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Members_leave_or_are_removed_by_the_owner()
    {
        var team = await NewTeamAsync();
        var leaver = await MemberAsync(team);
        var removed = await MemberAsync(team);
        var other = await MemberAsync(team);

        await other.Client.Delete($"/teams/{team.Id}/members/{removed.Id}").Expect(HttpStatusCode.Forbidden, "not_team_owner");
        await other.Client.Delete($"/teams/{team.Id}/members/{team.Owner.Id}").Expect(HttpStatusCode.BadRequest, "owner_cannot_leave");
        await team.Owner.Client.Delete($"/teams/{team.Id}/members/{team.Owner.Id}").Expect(HttpStatusCode.BadRequest, "owner_cannot_leave");
        await team.Owner.Client.Delete($"/teams/{team.Id}/members/999999999").Expect(HttpStatusCode.NotFound);

        await leaver.Client.Delete($"/teams/{team.Id}/members/{leaver.Id}").Expect(HttpStatusCode.NoContent);
        await team.Owner.Client.Delete($"/teams/{team.Id}/members/{removed.Id}").Expect(HttpStatusCode.NoContent);

        Assert.Equal(new[] { team.Owner.Id, other.Id }.Order(), (await GetAsync(team.Id)).Members.Select(x => x.User.Id).Order());

        // joining again is a new membership, the old one stays as history
        var invitation = await InviteAsync(team, leaver.Id);
        await leaver.Client.Post($"/team-requests/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);
        await using var db = TestDatabase.CreateContext();
        Assert.Equal(2, await db.TeamMembers.IgnoreQueryFilters().CountAsync(x => x.TeamId == team.Id && x.UserId == leaver.Id));
    }

    [Fact]
    public async Task Ownership_goes_to_a_member_and_the_old_owner_stays()
    {
        var team = await NewTeamAsync();
        var member = await MemberAsync(team);

        await team.Owner.Client.Post($"/teams/{team.Id}/transfer", new TeamUserRequest { UserId = member.Id }).Expect(HttpStatusCode.NoContent);

        var members = (await GetAsync(team.Id)).Members;
        Assert.Equal((member.Id, TeamRole.Owner, true), (members[0].User.Id, members[0].Role, members[0].CanApply));
        Assert.Equal((team.Owner.Id, TeamRole.Member, true), (members[1].User.Id, members[1].Role, members[1].CanApply));

        await team.Owner.Client.Post("/teams", new TeamNameRequest { Name = "Old owner's new team" }).Expect(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Transfers_that_are_refused()
    {
        var team = await NewTeamAsync();
        var member = await MemberAsync(team);
        var otherTeam = await NewTeamAsync();
        var invitation = await InviteAsync(team, otherTeam.Owner.Id);
        await otherTeam.Owner.Client.Post($"/team-requests/{invitation.Id}/accept").Expect(HttpStatusCode.NoContent);
        var outsider = await api.RegisterAsync();
        var path = $"/teams/{team.Id}/transfer";

        await team.Owner.Client.Post(path, new TeamUserRequest { UserId = otherTeam.Owner.Id }).Expect(HttpStatusCode.Conflict, "already_owner");
        await team.Owner.Client.Post(path, new TeamUserRequest { UserId = outsider.Id }).Expect(HttpStatusCode.NotFound);
        await member.Client.Post(path, new TeamUserRequest { UserId = member.Id }).Expect(HttpStatusCode.Forbidden, "not_team_owner");
    }

    // ---------- join link

    [Fact]
    public async Task The_join_link_lets_anyone_with_it_join()
    {
        var team = await NewTeamAsync();
        var member = await MemberAsync(team);
        var invited = await api.RegisterAsync();
        var invitation = await InviteAsync(team, invited.Id);
        var joiner = await api.RegisterAsync();
        var linkPath = $"/teams/{team.Id}/join-link";

        Assert.Null((await (await team.Owner.Client.Get(linkPath).Expect(HttpStatusCode.OK)).Read<JoinLinkDto>()).Code);
        await member.Client.Post(linkPath).Expect(HttpStatusCode.Forbidden, "not_team_owner");
        var code = (await (await team.Owner.Client.Post(linkPath).Expect(HttpStatusCode.OK)).Read<JoinLinkDto>()).Code!;
        Assert.Equal(code, (await (await team.Owner.Client.Get(linkPath)).Read<JoinLinkDto>()).Code);
        Assert.Equal(22, code.Length);

        var preview = await (await api.Client(app: null).Get($"/teams/join/{code}").Expect(HttpStatusCode.OK)).Read<TeamBriefDto>();
        Assert.Equal((team.Id, 2), (preview.Id, preview.MemberCount));

        var joined = await (await joiner.Client.Post($"/teams/join/{code}").Expect(HttpStatusCode.OK)).Read<TeamDto>();
        Assert.Contains(joined.Members, x => x.User.Id == joiner.Id && x.Role == TeamRole.Member && !x.CanApply);
        await joiner.Client.Post($"/teams/join/{code}").Expect(HttpStatusCode.Conflict, "already_member");

        // an open invitation is settled by joining through the link
        await invited.Client.Post($"/teams/join/{code}").Expect(HttpStatusCode.OK);
        await using (var db = TestDatabase.CreateContext())
            Assert.Equal(InvitationStatus.Accepted, (await db.TeamRequests.SingleAsync(x => x.Id == invitation.Id)).Status);

        // a new link replaces the old one, and the link can be switched off
        var newCode = (await (await team.Owner.Client.Post(linkPath)).Read<JoinLinkDto>()).Code!;
        await (await api.RegisterAsync()).Client.Post($"/teams/join/{code}").Expect(HttpStatusCode.NotFound, "join_link_invalid");
        await team.Owner.Client.Delete(linkPath).Expect(HttpStatusCode.NoContent);
        await api.Client(app: null).Get($"/teams/join/{newCode}").Expect(HttpStatusCode.NotFound, "join_link_invalid");
        Assert.Null((await (await team.Owner.Client.Get(linkPath)).Read<JoinLinkDto>()).Code);
    }

    // ---------- accounts

    [Fact]
    public async Task An_owner_with_teammates_can_not_delete_their_account()
    {
        var team = await NewTeamAsync();
        await MemberAsync(team);

        await team.Owner.Client.Post("/users/me/delete", new DeleteAccountRequest { Password = TestUsers.Password })
            .Expect(HttpStatusCode.Conflict, "owns_team");
        Assert.NotNull(await MemberOfAsync(team.Id, team.Owner.Id));
    }

    [Fact]
    public async Task An_owner_alone_takes_the_team_along_and_members_leave()
    {
        var lonely = await NewTeamAsync();
        var team = await NewTeamAsync();
        var member = await MemberAsync(team);
        var other = await NewTeamAsync();
        await ApplyAsync(member, other.Id);

        await lonely.Owner.Client.Post("/users/me/delete", new DeleteAccountRequest { Password = TestUsers.Password })
            .Expect(HttpStatusCode.NoContent);
        await member.Client.Post("/users/me/delete", new DeleteAccountRequest { Password = TestUsers.Password })
            .Expect(HttpStatusCode.NoContent);

        await api.Client(app: null).Get($"/teams/{lonely.Id}").Expect(HttpStatusCode.NotFound);
        Assert.Null(await MemberOfAsync(team.Id, member.Id));
        Assert.Empty(await RequestsOfAsync(other));
    }
}
