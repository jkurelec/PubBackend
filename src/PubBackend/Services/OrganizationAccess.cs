using Microsoft.EntityFrameworkCore;
using PubBackend.Common;
using PubBackend.Data;
using PubBackend.Data.Entities;

namespace PubBackend.Services;

// Answers "may this user do this in that organization?". Organizer access is membership,
// read from the database on every request, so it is never out of date like a role in a token would be.
public sealed class OrganizationAccess(PubDbContext db)
{
    public static readonly OrganizationRole[] OwnerOrAdmin = [OrganizationRole.Owner, OrganizationRole.Admin];
    public static readonly OrganizationRole[] AnyRole = [OrganizationRole.Owner, OrganizationRole.Admin, OrganizationRole.Host];

    // the user's role, if it is one of the allowed ones; 404 for an unknown organization, 403 otherwise
    public async Task<OrganizationRole> RequireRoleAsync(
        int organizationId, int userId, IReadOnlyCollection<OrganizationRole> allowed, CancellationToken ct)
    {
        var role = await db.OrganizationMembers
            .Where(x => x.OrganizationId == organizationId && x.UserId == userId)
            .Select(x => (OrganizationRole?)x.Role)
            .SingleOrDefaultAsync(ct);

        if (role is null)
        {
            if (!await db.Organizations.AnyAsync(x => x.Id == organizationId, ct))
                throw new NotFoundException("Organization not found.");

            throw new ForbiddenException("You are not a member of this organization.", "not_member");
        }

        return allowed.Contains(role.Value)
            ? role.Value
            : throw new ForbiddenException("Your role in this organization does not allow this.", "insufficient_role");
    }

    // organizer features (adding locations, map search) are for members of an organization
    public async Task RequireOrganizerAsync(int userId, CancellationToken ct)
    {
        if (!await db.OrganizationMembers.AnyAsync(x => x.UserId == userId, ct))
            throw new ForbiddenException("Only members of an organization can do this.", "not_an_organizer");
    }
}
