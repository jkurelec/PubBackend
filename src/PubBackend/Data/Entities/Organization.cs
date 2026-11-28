namespace PubBackend.Data.Entities;

public class Organization : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    // citext: unique regardless of letter case among the organizations that are not deleted
    public string Name { get; set; } = null!;

    // null means the frontend shows its default image
    public string? ProfileImage { get; set; }

    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }

    public List<OrganizationMember> Members { get; set; } = [];
    public List<OrganizationInvitation> Invitations { get; set; } = [];
    public List<Quiz> Quizzes { get; set; } = [];
}

// Who works for an organization and how much they may do. Owners and admins may do everything with
// every quiz of the organization; hosts only what each quiz they are assigned to allows them.
// A membership is never removed: leaving sets DeletedAt, and joining again makes a new row,
// so the rows are the history of who was in the organization and when.
public class OrganizationMember : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    public int OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public OrganizationRole Role { get; set; }

    // CreatedAt is when they joined, DeletedAt when they left or were removed
    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }
}

public enum OrganizationRole : short
{
    // exactly one per organization, and a user owns at most one organization
    Owner = 1,
    Admin = 2,
    // hosts at least one quiz of the organization; a host left without one leaves the organization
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

    public int? InvitedById { get; set; }
    public AppUser? InvitedBy { get; set; }

    // admin or host, never owner
    public OrganizationRole Role { get; set; }

    public InvitationStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RespondedAt { get; set; }

    // for a host: the quizzes they get, with what they may do in each
    public List<OrganizationInvitationQuiz> Quizzes { get; set; } = [];
}

public enum InvitationStatus : short
{
    Pending = 1,
    Accepted = 2,
    Declined = 3,
    Cancelled = 4,
    Expired = 5
}
