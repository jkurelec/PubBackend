namespace PubBackend.Data.Entities;

public class Organization
{
    public int Id { get; set; }

    // citext: unique regardless of letter case
    public string Name { get; set; } = null!;

    // null means the frontend shows its default image
    public string? ProfileImage { get; set; }

    public DateTime CreatedAt { get; set; }

    public List<OrganizationMember> Members { get; set; } = [];
    public List<OrganizationInvitation> Invitations { get; set; } = [];
}

// Who works for an organization and how much they may do. Owners and admins may do everything with
// every quiz of the organization; hosts only what each quiz they are assigned to allows them.
public class OrganizationMember
{
    public int OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public OrganizationRole Role { get; set; }

    public DateTime JoinedAt { get; set; }
}

public enum OrganizationRole : short
{
    // exactly one per organization, and a user owns at most one organization
    Owner = 1,
    Admin = 2,
    Host = 3
}

// An offer to join an organization. A user has at most one pending invitation per organization;
// answered, cancelled and expired ones stay as history.
public class OrganizationInvitation
{
    public int Id { get; set; }

    public int OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;

    // kept when that user's account is deleted
    public int? InvitedById { get; set; }
    public AppUser? InvitedBy { get; set; }

    // admin or host, never owner
    public OrganizationRole Role { get; set; }

    public InvitationStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RespondedAt { get; set; }
}

public enum InvitationStatus : short
{
    Pending = 1,
    Accepted = 2,
    Declined = 3,
    Cancelled = 4,
    Expired = 5
}
