using Microsoft.EntityFrameworkCore;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Dtos;

namespace PubBackend.Services;

public sealed class OrganizationService(PubDbContext db, OrganizationAccess access, TimeProvider time)
{
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(14);

    private static readonly OrganizationRole[] OwnerOnly = [OrganizationRole.Owner];

    // ---------- organizations

    public Task<PagedResult<OrganizationDto>> SearchAsync(string? search, PageRequest page, CancellationToken ct)
    {
        var query = db.Organizations.AsQueryable();
        foreach (var word in LikePattern.Words(search))
        {
            var pattern = LikePattern.Contains(word);
            query = query.Where(x =>
                EF.Functions.ILike(EF.Functions.Unaccent(x.Name), EF.Functions.Unaccent(pattern), LikePattern.EscapeCharacter));
        }

        return ToDto(query.OrderBy(x => x.Name).ThenBy(x => x.Id)).ToPagedResultAsync(page, ct);
    }

    public async Task<OrganizationDto> GetAsync(int id, CancellationToken ct) =>
        await ToDto(db.Organizations.Where(x => x.Id == id)).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException("Organization not found.");

    public Task<List<MyOrganizationDto>> MineAsync(int userId, CancellationToken ct) =>
        db.OrganizationMembers
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.Organization.Name)
            .Select(x => new MyOrganizationDto(x.OrganizationId, x.Organization.Name, x.Organization.ProfileImage, x.Role))
            .ToListAsync(ct);

    public async Task<OrganizationDto> CreateAsync(int userId, OrganizationNameRequest request, CancellationToken ct)
    {
        if (await db.OrganizationMembers.AnyAsync(x => x.UserId == userId && x.Role == OrganizationRole.Owner, ct))
            throw new ConflictException("You already own an organization.", "already_owner");

        var name = request.Name.Trim();
        await EnsureNameFreeAsync(name, null, ct);

        var organization = new Organization
        {
            Name = name,
            Members = [new OrganizationMember { UserId = userId, Role = OrganizationRole.Owner }]
        };

        db.Organizations.Add(organization);
        await db.SaveChangesAsync(ct);

        return await GetAsync(organization.Id, ct);
    }

    public async Task<OrganizationDto> RenameAsync(int id, int userId, OrganizationNameRequest request, CancellationToken ct)
    {
        await access.RequireRoleAsync(id, userId, OrganizationAccess.OwnerOrAdmin, ct);

        var name = request.Name.Trim();
        await EnsureNameFreeAsync(name, id, ct);

        var organization = await db.Organizations.SingleAsync(x => x.Id == id, ct);
        organization.Name = name;
        await db.SaveChangesAsync(ct);

        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(int id, int userId, CancellationToken ct)
    {
        await access.RequireRoleAsync(id, userId, OwnerOnly, ct);

        if (await db.Quizzes.AnyAsync(x => x.OrganizationId == id, ct))
            throw new ConflictException("Delete the organization's quizzes first.", "organization_has_quizzes");

        // everyone leaves and open invitations are cancelled
        await Memberships.EndAsync(db, db.OrganizationMembers.Where(x => x.OrganizationId == id), ct);
        var now = time.GetUtcNow().UtcDateTime;
        foreach (var invitation in await db.OrganizationInvitations
                     .Where(x => x.OrganizationId == id && x.Status == InvitationStatus.Pending).ToListAsync(ct))
        {
            invitation.Status = InvitationStatus.Cancelled;
            invitation.RespondedAt = now;
        }

        db.Organizations.Remove(await db.Organizations.SingleAsync(x => x.Id == id, ct));
        await db.SaveChangesAsync(ct);
    }

    // ---------- members

    public async Task<PagedResult<MemberDto>> MembersAsync(int id, PageRequest page, CancellationToken ct)
    {
        if (!await db.Organizations.AnyAsync(x => x.Id == id, ct))
            throw new NotFoundException("Organization not found.");

        return await db.OrganizationMembers
            .Where(x => x.OrganizationId == id)
            .OrderBy(x => x.Role).ThenBy(x => x.User.Username)
            .Select(x => new MemberDto(
                new UserBriefDto(x.User.Id, x.User.Username, x.User.Rating, x.User.ProfileImage), x.Role, x.CreatedAt))
            .ToPagedResultAsync(page, ct);
    }

    // The owner makes admins and hosts; the owner's own role only changes through a transfer.
    // A new admin's quiz assignments end (admins may do everything), a new host gets the quizzes in the request.
    public async Task ChangeRoleAsync(int id, int ownerId, int memberId, ChangeRoleRequest request, CancellationToken ct)
    {
        await access.RequireRoleAsync(id, ownerId, OwnerOnly, ct);
        var role = AdminOrHost(request.Role!.Value);

        var member = await FindMemberAsync(id, memberId, ct);
        if (member.Role == OrganizationRole.Owner)
            throw new BadRequestException("The owner's role changes by transferring ownership.", "owner_role");
        if (member.Role == role)
            throw new BadRequestException("The member already has that role.", "role_unchanged");

        var quizzes = await Memberships.CheckAssignmentsAsync(db, id, role, request.Quizzes, ct);
        if (role == OrganizationRole.Admin)
            db.QuizHosts.RemoveRange(await db.QuizHosts.Where(x => x.MemberId == member.Id).ToListAsync(ct));
        else
            Memberships.AddHosts(db, member, quizzes);

        member.Role = role;
        await db.SaveChangesAsync(ct);
    }

    // removing someone, or leaving when it is yourself; the owner can neither leave nor be removed
    public async Task RemoveMemberAsync(int id, int userId, int memberId, CancellationToken ct)
    {
        var role = await access.RequireRoleAsync(id, userId, OrganizationAccess.AnyRole, ct);
        var member = await FindMemberAsync(id, memberId, ct);

        if (member.Role == OrganizationRole.Owner)
            throw new BadRequestException("The owner can't leave or be removed. Transfer ownership first.", "owner_cannot_leave");

        var allowed = userId == memberId
            || role == OrganizationRole.Owner
            || (role == OrganizationRole.Admin && member.Role == OrganizationRole.Host);
        if (!allowed)
            throw new ForbiddenException("Your role in this organization does not allow this.", "insufficient_role");

        await Memberships.EndAsync(db, db.OrganizationMembers.Where(x => x.Id == member.Id), ct);
        await db.SaveChangesAsync(ct);
    }

    // ownership goes to an admin, who must not own another organization; the old owner becomes an admin
    public async Task TransferOwnershipAsync(int id, int ownerId, TransferOwnershipRequest request, CancellationToken ct)
    {
        await access.RequireRoleAsync(id, ownerId, OwnerOnly, ct);

        var newOwner = await FindMemberAsync(id, request.UserId!.Value, ct);
        if (newOwner.Role != OrganizationRole.Admin)
            throw new BadRequestException("Ownership can only go to an admin of the organization.", "transfer_to_admin_only");

        if (await db.OrganizationMembers.AnyAsync(x => x.UserId == newOwner.UserId && x.Role == OrganizationRole.Owner, ct))
            throw new ConflictException("That admin already owns another organization.", "already_owner");

        var owner = await FindMemberAsync(id, ownerId, ct);

        // two saves: the database allows only one owner at any moment
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        owner.Role = OrganizationRole.Admin;
        await db.SaveChangesAsync(ct);
        newOwner.Role = OrganizationRole.Owner;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // ---------- invitations

    // the owner invites admins and hosts, an admin only hosts; a host is invited to at least one quiz
    public async Task<InvitationDto> InviteAsync(int id, int userId, InviteMemberRequest request, CancellationToken ct)
    {
        var role = await access.RequireRoleAsync(id, userId, OrganizationAccess.OwnerOrAdmin, ct);
        var invitedRole = AdminOrHost(request.Role!.Value);
        if (invitedRole == OrganizationRole.Admin && role != OrganizationRole.Owner)
            throw new ForbiddenException("Only the owner can invite admins.", "insufficient_role");

        var quizzes = await Memberships.CheckAssignmentsAsync(db, id, invitedRole, request.Quizzes, ct);

        var invitedId = request.UserId!.Value;
        if (!await db.Users.AnyAsync(x => x.Id == invitedId && x.DeletedAt == null, ct))
            throw new NotFoundException("User not found.");

        if (await db.OrganizationMembers.AnyAsync(x => x.OrganizationId == id && x.UserId == invitedId, ct))
            throw new ConflictException("That user is already a member.", "already_member");

        var now = time.GetUtcNow().UtcDateTime;

        // an old invitation that ran out does not block a new one
        await db.OrganizationInvitations
            .Where(x => x.OrganizationId == id && x.UserId == invitedId && x.Status == InvitationStatus.Pending && x.ExpiresAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, InvitationStatus.Expired).SetProperty(x => x.RespondedAt, now), ct);

        if (await db.OrganizationInvitations.AnyAsync(
                x => x.OrganizationId == id && x.UserId == invitedId && x.Status == InvitationStatus.Pending, ct))
            throw new ConflictException("That user already has an open invitation.", "already_invited");

        var invitation = new OrganizationInvitation
        {
            OrganizationId = id,
            UserId = invitedId,
            InvitedById = userId,
            Role = invitedRole,
            Status = InvitationStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now + InvitationLifetime,
            Quizzes = quizzes.Select(x => new OrganizationInvitationQuiz
            {
                OrganizationId = id,
                QuizId = x.QuizId!.Value,
                ManageEditions = x.ManageEditions,
                ManageQuestions = x.ManageQuestions,
                ManageApplications = x.ManageApplications
            }).ToList()
        };
        db.OrganizationInvitations.Add(invitation);
        await db.SaveChangesAsync(ct);

        return await ToDto(db.OrganizationInvitations.Where(x => x.Id == invitation.Id)).SingleAsync(ct);
    }

    public async Task<List<InvitationDto>> OpenInvitationsAsync(int id, int userId, CancellationToken ct)
    {
        await access.RequireRoleAsync(id, userId, OrganizationAccess.OwnerOrAdmin, ct);
        var now = time.GetUtcNow().UtcDateTime;

        return await ToDto(db.OrganizationInvitations
                .Where(x => x.OrganizationId == id && x.Status == InvitationStatus.Pending && x.ExpiresAt > now)
                .OrderByDescending(x => x.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task CancelInvitationAsync(int id, int userId, int invitationId, CancellationToken ct)
    {
        await access.RequireRoleAsync(id, userId, OrganizationAccess.OwnerOrAdmin, ct);
        var now = time.GetUtcNow().UtcDateTime;

        var cancelled = await db.OrganizationInvitations
            .Where(x => x.Id == invitationId && x.OrganizationId == id && x.Status == InvitationStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, InvitationStatus.Cancelled).SetProperty(x => x.RespondedAt, now), ct);

        if (cancelled == 0)
            throw new NotFoundException("Invitation not found.");
    }

    public Task<List<InvitationDto>> MyInvitationsAsync(int userId, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return ToDto(db.OrganizationInvitations
                .Where(x => x.UserId == userId && x.Status == InvitationStatus.Pending && x.ExpiresAt > now)
                .OrderByDescending(x => x.CreatedAt))
            .ToListAsync(ct);
    }

    // accepting makes the user a member with the invited role, and a host of the invitation's quizzes
    public async Task RespondAsync(int userId, int invitationId, bool accept, CancellationToken ct)
    {
        var invitation = await db.OrganizationInvitations
            .Include(x => x.Quizzes)
            .SingleOrDefaultAsync(x => x.Id == invitationId && x.UserId == userId && x.Status == InvitationStatus.Pending, ct)
            ?? throw new NotFoundException("Invitation not found.");

        var now = time.GetUtcNow().UtcDateTime;
        invitation.RespondedAt = now;

        if (invitation.ExpiresAt <= now)
        {
            invitation.Status = InvitationStatus.Expired;
            await db.SaveChangesAsync(ct);
            throw new BadRequestException("This invitation has expired. Ask for a new one.", "invitation_expired");
        }

        if (!accept)
        {
            invitation.Status = InvitationStatus.Declined;
            await db.SaveChangesAsync(ct);
            return;
        }

        // the quizzes of a host invitation were all deleted since
        if (invitation.Role == OrganizationRole.Host && invitation.Quizzes.Count == 0)
        {
            invitation.Status = InvitationStatus.Cancelled;
            await db.SaveChangesAsync(ct);
            throw new ConflictException("The quizzes of this invitation no longer exist. Ask for a new one.", "invitation_outdated");
        }

        invitation.Status = InvitationStatus.Accepted;
        var member = new OrganizationMember { OrganizationId = invitation.OrganizationId, UserId = userId, Role = invitation.Role };
        db.OrganizationMembers.Add(member);
        Memberships.AddHosts(db, member, invitation.Quizzes.Select(x => new QuizAssignmentRequest
        {
            QuizId = x.QuizId,
            ManageEditions = x.ManageEditions,
            ManageQuestions = x.ManageQuestions,
            ManageApplications = x.ManageApplications
        }));

        await db.SaveChangesAsync(ct);
    }

    // ---------- helpers

    private async Task EnsureNameFreeAsync(string name, int? exceptId, CancellationToken ct)
    {
        if (await db.Organizations.AnyAsync(x => x.Name == name && x.Id != exceptId, ct))
            throw new ConflictException("That name is taken.", "name_taken");
    }

    private async Task<OrganizationMember> FindMemberAsync(int id, int userId, CancellationToken ct) =>
        await db.OrganizationMembers.SingleOrDefaultAsync(x => x.OrganizationId == id && x.UserId == userId, ct)
        ?? throw new NotFoundException("Member not found.");

    private static OrganizationRole AdminOrHost(OrganizationRole role) =>
        role is OrganizationRole.Admin or OrganizationRole.Host
            ? role
            : throw new BadRequestException("The role must be Admin or Host.", "invalid_role");

    private static IQueryable<OrganizationDto> ToDto(IQueryable<Organization> query) =>
        query.Select(x => new OrganizationDto(
            x.Id,
            x.Name,
            x.ProfileImage,
            x.Members
                .Where(m => m.Role == OrganizationRole.Owner)
                .Select(m => new UserBriefDto(m.User.Id, m.User.Username, m.User.Rating, m.User.ProfileImage))
                .First(),
            x.Members.Count,
            x.CreatedAt));

    private static IQueryable<InvitationDto> ToDto(IQueryable<OrganizationInvitation> query) =>
        query.Select(x => new InvitationDto(
            x.Id,
            x.OrganizationId,
            x.Organization.Name,
            new UserBriefDto(x.User.Id, x.User.Username, x.User.Rating, x.User.ProfileImage),
            x.InvitedBy == null
                ? null
                : new UserBriefDto(x.InvitedBy.Id, x.InvitedBy.Username, x.InvitedBy.Rating, x.InvitedBy.ProfileImage),
            x.Role,
            x.Status,
            x.CreatedAt,
            x.ExpiresAt,
            x.Quizzes
                .OrderBy(q => q.QuizId)
                .Select(q => new InvitationQuizDto(
                    q.QuizId, q.Quiz.Name, new QuizPermissionsDto(q.ManageEditions, q.ManageQuestions, q.ManageApplications)))
                .ToList()));
}
