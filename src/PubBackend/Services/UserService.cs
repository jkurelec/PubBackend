using Microsoft.EntityFrameworkCore;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;
using PubBackend.Dtos;

namespace PubBackend.Services;

public sealed class UserService(PubDbContext db, AuthService auth, TeamService teams, TimeProvider time)
{
    public async Task<UserBriefDto> GetBriefAsync(int id, CancellationToken ct) =>
        await db.Users
            .Where(x => x.Id == id && x.DeletedAt == null)
            .Select(x => new UserBriefDto(x.Id, x.Username, x.Rating, x.ProfileImage))
            .SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException("User not found.");

    public Task<PagedResult<UserBriefDto>> SearchAsync(
        string? username, UserSort sort, PageRequest page, CancellationToken ct)
    {
        var query = db.Users.Where(x => x.DeletedAt == null);

        // citext, so this match ignores letter case
        if (!string.IsNullOrWhiteSpace(username))
            query = query.Where(x => x.Username.Contains(username.Trim()));

        query = sort switch
        {
            UserSort.Username => query.OrderBy(x => x.Username),
            UserSort.Newest => query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id),
            _ => query.OrderByDescending(x => x.Rating).ThenBy(x => x.Id)
        };

        return query
            .Select(x => new UserBriefDto(x.Id, x.Username, x.Rating, x.ProfileImage))
            .ToPagedResultAsync(page, ct);
    }

    public async Task<CurrentUserDto> GetCurrentAsync(int userId, CancellationToken ct) =>
        await db.Users
            .Where(x => x.Id == userId && x.DeletedAt == null)
            .Select(x => new CurrentUserDto(
                x.Id, x.Username, x.Email, x.FirstName, x.LastName, x.Rating, x.ProfileImage, x.IsAdmin,
                x.PasswordHash != null,
                x.ExternalLogins.Any(l => l.Provider == ExternalLoginProviders.Google),
                x.CreatedAt))
            .SingleOrDefaultAsync(ct)
        ?? throw new UnauthorizedException();

    public async Task<CurrentUserDto> UpdateProfileAsync(int userId, UpdateProfileRequest request, CancellationToken ct)
    {
        var user = await auth.GetActiveUserAsync(userId, ct);
        await auth.EnsureUsernameFreeAsync(request.Username, userId, ct);

        user.Username = request.Username;
        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        await db.SaveChangesAsync(ct);

        return await GetCurrentAsync(userId, ct);
    }

    // Anonymizes the account: the row stays, so results, teams and history that point at it stay valid,
    // but nothing in it identifies the person anymore and it can not log in.
    public async Task DeleteAccountAsync(int userId, DeleteAccountRequest request, CancellationToken ct)
    {
        var user = await auth.GetActiveUserAsync(userId, ct);

        if (user.PasswordHash is not null)
            auth.VerifyPassword(user, request.Password);

        // an organization always has an owner, so the owner hands it over or deletes it first
        if (await db.OrganizationMembers.AnyAsync(x => x.UserId == userId && x.Role == OrganizationRole.Owner, ct))
            throw new ConflictException("You own an organization. Transfer ownership or delete it first.", "owns_organization");

        // refused for an owner with teammates; otherwise saved together with the rest below
        await teams.LeaveAllAsync(userId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        user.Username = $"{AuthService.DeletedUsernamePrefix}{user.Id}";
        user.Email = $"{AuthService.DeletedUsernamePrefix}{user.Id}@deleted.invalid";
        user.FirstName = "";
        user.LastName = "";
        user.PasswordHash = null;
        user.IsAdmin = false;
        user.ProfileImage = null;
        user.DeletedAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        await db.UserExternalLogins.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserSessions.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        // memberships end and open invitations to them are cancelled; both stay as history
        await Memberships.EndAsync(db, db.OrganizationMembers.Where(x => x.UserId == userId), ct);
        var now = time.GetUtcNow().UtcDateTime;
        await db.OrganizationInvitations
            .Where(x => x.UserId == userId && x.Status == InvitationStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, InvitationStatus.Cancelled).SetProperty(x => x.RespondedAt, now), ct);
        await db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);
    }
}
