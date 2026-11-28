using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Dtos;

namespace PubBackend.Services;

// Teams, their members, invitations, applications and the join link. Anyone may look; the owner manages the team.
public sealed class TeamService(PubDbContext db, TimeProvider time)
{
    public static readonly TimeSpan RequestLifetime = TimeSpan.FromDays(14);

    // ---------- teams

    public Task<PagedResult<TeamBriefDto>> SearchAsync(string? search, PageRequest page, CancellationToken ct)
    {
        var query = db.Teams.AsQueryable();
        foreach (var word in LikePattern.Words(search))
        {
            var pattern = LikePattern.Contains(word);
            query = query.Where(x =>
                EF.Functions.ILike(EF.Functions.Unaccent(x.Name), EF.Functions.Unaccent(pattern), LikePattern.EscapeCharacter));
        }

        return Brief(query.OrderBy(x => x.Name).ThenBy(x => x.Id)).ToPagedResultAsync(page, ct);
    }

    public async Task<TeamDto> GetAsync(int id, CancellationToken ct) =>
        await db.Teams
            .Where(x => x.Id == id)
            .Select(x => new TeamDto(
                x.Id,
                x.Name,
                x.ProfileImage,
                x.Members
                    .OrderBy(m => m.Role).ThenBy(m => m.User.Username)
                    .Select(m => new TeamMemberDto(
                        new UserBriefDto(m.User.Id, m.User.Username, m.User.Rating, m.User.ProfileImage), m.Role, m.CanApply, m.CreatedAt))
                    .ToList(),
                x.CreatedAt))
            .SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException("Team not found.");

    public Task<List<MyTeamDto>> MineAsync(int userId, CancellationToken ct) =>
        db.TeamMembers
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.Team.Name).ThenBy(x => x.TeamId)
            .Select(x => new MyTeamDto(x.TeamId, x.Team.Name, x.Team.ProfileImage, x.Role, x.CanApply))
            .ToListAsync(ct);

    public async Task<TeamDto> CreateAsync(int userId, TeamNameRequest request, CancellationToken ct)
    {
        if (await db.TeamMembers.AnyAsync(x => x.UserId == userId && x.Role == TeamRole.Owner, ct))
            throw new ConflictException("You already own a team.", "already_owner");

        var team = new Team
        {
            Name = request.Name.Trim(),
            Members = [new TeamMember { UserId = userId, Role = TeamRole.Owner, CanApply = true }]
        };
        db.Teams.Add(team);
        await db.SaveChangesAsync(ct);

        return await GetAsync(team.Id, ct);
    }

    public async Task<TeamDto> RenameAsync(int id, int userId, TeamNameRequest request, CancellationToken ct)
    {
        var team = await OwnedAsync(id, userId, ct);
        team.Name = request.Name.Trim();
        await db.SaveChangesAsync(ct);

        return await GetAsync(id, ct);
    }

    // its results stay with its name; members leave, open requests are cancelled and the join link stops working
    public async Task DeleteAsync(int id, int userId, CancellationToken ct)
    {
        var team = await OwnedAsync(id, userId, ct);
        await EndTeamAsync(team, ct);
        await db.SaveChangesAsync(ct);
    }

    // ---------- members

    // the owner decides who may sign the team up for editions; the owner always may
    public async Task ChangeMemberAsync(int id, int userId, int memberId, TeamMemberRequest request, CancellationToken ct)
    {
        await OwnedAsync(id, userId, ct);
        var member = await FindMemberAsync(id, memberId, ct);
        if (member.Role == TeamRole.Owner)
            throw new BadRequestException("The owner can always sign the team up.", "owner_can_apply");

        member.CanApply = request.CanApply!.Value;
        await db.SaveChangesAsync(ct);
    }

    // the owner removes members; with your own id it is leaving; the owner hands the team over before leaving
    public async Task RemoveMemberAsync(int id, int userId, int memberId, CancellationToken ct)
    {
        var team = await db.Teams.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Team not found.");
        var member = await FindMemberAsync(id, memberId, ct);

        if (member.Role == TeamRole.Owner)
            throw new BadRequestException("The owner can't leave or be removed. Hand the team over first.", "owner_cannot_leave");
        if (userId != memberId && !await IsOwnerAsync(team.Id, userId, ct))
            throw new ForbiddenException("Only the team's owner can do this.", "not_team_owner");

        db.TeamMembers.Remove(member);
        await db.SaveChangesAsync(ct);
    }

    // ownership goes to a member who owns no other team; the old owner stays as a member who may sign the team up
    public async Task TransferAsync(int id, int userId, TeamUserRequest request, CancellationToken ct)
    {
        await OwnedAsync(id, userId, ct);
        var newOwner = await FindMemberAsync(id, request.UserId!.Value, ct);

        if (await db.TeamMembers.AnyAsync(x => x.UserId == newOwner.UserId && x.Role == TeamRole.Owner, ct))
            throw new ConflictException("That member already owns a team.", "already_owner");

        var owner = await FindMemberAsync(id, userId, ct);

        // two saves: the database allows only one owner at any moment
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        owner.Role = TeamRole.Member;
        await db.SaveChangesAsync(ct);
        newOwner.Role = TeamRole.Owner;
        newOwner.CanApply = true;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // ---------- invitations and applications

    // an invitation to someone who applied is the same as accepting their application
    public async Task<(TeamRequestDto Request, bool Created)> InviteAsync(int id, int userId, TeamUserRequest request, CancellationToken ct)
    {
        await OwnedAsync(id, userId, ct);
        var invitedId = request.UserId!.Value;
        if (!await db.Users.AnyAsync(x => x.Id == invitedId && x.DeletedAt == null, ct))
            throw new NotFoundException("User not found.");

        return await OpenAsync(id, invitedId, TeamRequestKind.Invitation, userId, ct);
    }

    // applying to a team that invited you is the same as accepting the invitation
    public async Task<(TeamRequestDto Request, bool Created)> ApplyAsync(int id, int userId, CancellationToken ct)
    {
        if (!await db.Teams.AnyAsync(x => x.Id == id, ct))
            throw new NotFoundException("Team not found.");

        return await OpenAsync(id, userId, TeamRequestKind.Application, null, ct);
    }

    // the team's owner sees its open invitations and applications
    public async Task<List<TeamRequestDto>> OpenRequestsAsync(int id, int userId, CancellationToken ct)
    {
        await OwnedAsync(id, userId, ct);
        var now = Now;

        return await ToDto(db.TeamRequests
                .Where(x => x.TeamId == id && x.Status == InvitationStatus.Pending && x.ExpiresAt > now)
                .OrderByDescending(x => x.CreatedAt))
            .ToListAsync(ct);
    }

    // the invitations the user got and the applications they made, while open
    public Task<List<TeamRequestDto>> MyRequestsAsync(int userId, CancellationToken ct)
    {
        var now = Now;
        return ToDto(db.TeamRequests
                .Where(x => x.UserId == userId && x.Status == InvitationStatus.Pending && x.ExpiresAt > now)
                .OrderByDescending(x => x.CreatedAt))
            .ToListAsync(ct);
    }

    // the user answers an invitation, the team's owner an application
    public async Task RespondAsync(int requestId, int userId, bool accept, CancellationToken ct)
    {
        var request = await AnswerableAsync(requestId, userId, ct);
        var now = Now;
        request.RespondedAt = now;

        if (request.ExpiresAt <= now)
        {
            request.Status = InvitationStatus.Expired;
            await db.SaveChangesAsync(ct);
            throw new BadRequestException("This request has expired. Send a new one.", "request_expired");
        }

        request.Status = accept ? InvitationStatus.Accepted : InvitationStatus.Declined;
        if (accept)
            db.TeamMembers.Add(new TeamMember { TeamId = request.TeamId, UserId = request.UserId, Role = TeamRole.Member });

        await db.SaveChangesAsync(ct);
    }

    // the owner takes back an invitation, the user withdraws an application
    public async Task CancelAsync(int requestId, int userId, CancellationToken ct)
    {
        var request = await db.TeamRequests.SingleOrDefaultAsync(x => x.Id == requestId && x.Status == InvitationStatus.Pending, ct);
        var allowed = request is not null && (request.Kind == TeamRequestKind.Invitation
            ? await IsOwnerAsync(request.TeamId, userId, ct)
            : request.UserId == userId);
        if (!allowed)
            throw new NotFoundException("Request not found.");

        request!.Status = InvitationStatus.Cancelled;
        request.RespondedAt = Now;
        await db.SaveChangesAsync(ct);
    }

    // ---------- join link

    public async Task<JoinLinkDto> JoinLinkAsync(int id, int userId, CancellationToken ct) =>
        new((await OwnedAsync(id, userId, ct)).JoinCode);

    // a new code; the old link stops working
    public async Task<JoinLinkDto> NewJoinLinkAsync(int id, int userId, CancellationToken ct)
    {
        var team = await OwnedAsync(id, userId, ct);
        team.JoinCode = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        await db.SaveChangesAsync(ct);
        return new JoinLinkDto(team.JoinCode);
    }

    public async Task DisableJoinLinkAsync(int id, int userId, CancellationToken ct)
    {
        var team = await OwnedAsync(id, userId, ct);
        team.JoinCode = null;
        await db.SaveChangesAsync(ct);
    }

    // what the link leads to, so the app can ask "join this team?"
    public async Task<TeamBriefDto> PreviewJoinAsync(string code, CancellationToken ct) =>
        await Brief(db.Teams.Where(x => x.JoinCode == code)).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException("This link does not work anymore.", "join_link_invalid");

    // joining by link needs no answer; an open request between the two is settled by it
    public async Task<TeamDto> JoinAsync(string code, int userId, CancellationToken ct)
    {
        var team = await db.Teams.SingleOrDefaultAsync(x => x.JoinCode == code, ct)
            ?? throw new NotFoundException("This link does not work anymore.", "join_link_invalid");
        await EnsureNotMemberAsync(team.Id, userId, ct);

        var now = Now;
        foreach (var open in await db.TeamRequests
                     .Where(x => x.TeamId == team.Id && x.UserId == userId && x.Status == InvitationStatus.Pending).ToListAsync(ct))
        {
            open.Status = InvitationStatus.Accepted;
            open.RespondedAt = now;
        }

        db.TeamMembers.Add(new TeamMember { TeamId = team.Id, UserId = userId, Role = TeamRole.Member });
        await db.SaveChangesAsync(ct);

        return await GetAsync(team.Id, ct);
    }

    // ---------- account deletion

    // An owner with teammates hands the team over first; an owner alone takes the team with them.
    // Memberships end and open requests are cancelled. The caller saves.
    internal async Task LeaveAllAsync(int userId, CancellationToken ct)
    {
        var owned = await db.TeamMembers
            .Where(x => x.UserId == userId && x.Role == TeamRole.Owner)
            .Select(x => x.Team)
            .SingleOrDefaultAsync(ct);

        if (owned is not null)
        {
            if (await db.TeamMembers.AnyAsync(x => x.TeamId == owned.Id && x.UserId != userId, ct))
                throw new ConflictException("You own a team with other members. Hand it over or delete it first.", "owns_team");
            await EndTeamAsync(owned, ct);
        }

        db.TeamMembers.RemoveRange(await db.TeamMembers.Where(x => x.UserId == userId).ToListAsync(ct));
        var now = Now;
        foreach (var open in await db.TeamRequests.Where(x => x.UserId == userId && x.Status == InvitationStatus.Pending).ToListAsync(ct))
        {
            open.Status = InvitationStatus.Cancelled;
            open.RespondedAt = now;
        }
    }

    // ---------- helpers

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // A new invitation or application, unless the other side already asked: then the user joins.
    private async Task<(TeamRequestDto Request, bool Created)> OpenAsync(
        int teamId, int userId, TeamRequestKind kind, int? invitedById, CancellationToken ct)
    {
        await EnsureNotMemberAsync(teamId, userId, ct);
        var now = Now;

        // an old request that ran out does not block a new one (written at once, before the new one is added)
        await db.TeamRequests
            .Where(x => x.TeamId == teamId && x.UserId == userId && x.Status == InvitationStatus.Pending && x.ExpiresAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, InvitationStatus.Expired).SetProperty(x => x.RespondedAt, now), ct);

        var open = await db.TeamRequests
            .SingleOrDefaultAsync(x => x.TeamId == teamId && x.UserId == userId && x.Status == InvitationStatus.Pending, ct);

        if (open is not null && open.Kind == kind)
            throw new ConflictException(
                kind == TeamRequestKind.Invitation ? "That user already has an open invitation." : "You already applied to this team.",
                kind == TeamRequestKind.Invitation ? "already_invited" : "already_applied");

        if (open is not null)
        {
            open.Status = InvitationStatus.Accepted;
            open.RespondedAt = now;
            db.TeamMembers.Add(new TeamMember { TeamId = teamId, UserId = userId, Role = TeamRole.Member });
            await db.SaveChangesAsync(ct);
            return (await ToDto(db.TeamRequests.Where(x => x.Id == open.Id)).SingleAsync(ct), false);
        }

        var request = new TeamRequest
        {
            TeamId = teamId,
            UserId = userId,
            Kind = kind,
            InvitedById = invitedById,
            Status = InvitationStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now + RequestLifetime
        };
        db.TeamRequests.Add(request);
        await db.SaveChangesAsync(ct);

        return (await ToDto(db.TeamRequests.Where(x => x.Id == request.Id)).SingleAsync(ct), true);
    }

    // an open request the user may answer: their own invitation, or an application to the team they own
    private async Task<TeamRequest> AnswerableAsync(int requestId, int userId, CancellationToken ct)
    {
        var request = await db.TeamRequests.SingleOrDefaultAsync(x => x.Id == requestId && x.Status == InvitationStatus.Pending, ct);
        var allowed = request is not null && (request.Kind == TeamRequestKind.Invitation
            ? request.UserId == userId
            : await IsOwnerAsync(request.TeamId, userId, ct));

        return allowed ? request! : throw new NotFoundException("Request not found.");
    }

    private async Task EndTeamAsync(Team team, CancellationToken ct)
    {
        team.JoinCode = null;
        db.TeamMembers.RemoveRange(await db.TeamMembers.Where(x => x.TeamId == team.Id).ToListAsync(ct));

        var now = Now;
        foreach (var open in await db.TeamRequests.Where(x => x.TeamId == team.Id && x.Status == InvitationStatus.Pending).ToListAsync(ct))
        {
            open.Status = InvitationStatus.Cancelled;
            open.RespondedAt = now;
        }

        db.Teams.Remove(team);
    }

    // the team, if the user owns it; 404 for an unknown team, 403 otherwise
    private async Task<Team> OwnedAsync(int id, int userId, CancellationToken ct)
    {
        var team = await db.Teams.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Team not found.");
        return await IsOwnerAsync(id, userId, ct)
            ? team
            : throw new ForbiddenException("Only the team's owner can do this.", "not_team_owner");
    }

    private Task<bool> IsOwnerAsync(int teamId, int userId, CancellationToken ct) =>
        db.TeamMembers.AnyAsync(x => x.TeamId == teamId && x.UserId == userId && x.Role == TeamRole.Owner, ct);

    private async Task EnsureNotMemberAsync(int teamId, int userId, CancellationToken ct)
    {
        if (await db.TeamMembers.AnyAsync(x => x.TeamId == teamId && x.UserId == userId, ct))
            throw new ConflictException("Already a member of this team.", "already_member");
    }

    private async Task<TeamMember> FindMemberAsync(int teamId, int userId, CancellationToken ct) =>
        await db.TeamMembers.SingleOrDefaultAsync(x => x.TeamId == teamId && x.UserId == userId, ct)
        ?? throw new NotFoundException("Member not found.");

    private static IQueryable<TeamBriefDto> Brief(IQueryable<Team> query) =>
        query.Select(x => new TeamBriefDto(x.Id, x.Name, x.ProfileImage, x.Members.Count));

    private static IQueryable<TeamRequestDto> ToDto(IQueryable<TeamRequest> query) =>
        query.Select(x => new TeamRequestDto(
            x.Id,
            x.Kind,
            x.TeamId,
            x.Team.Name,
            new UserBriefDto(x.User.Id, x.User.Username, x.User.Rating, x.User.ProfileImage),
            x.Status,
            x.CreatedAt,
            x.ExpiresAt));
}
