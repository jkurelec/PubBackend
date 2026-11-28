namespace PubBackend.Data.Entities;

// A pub quiz team. Names need not be unique. The owner manages it; a user owns at most one team
// but can be a member of any number.
public class Team : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;

    // null means the frontend shows its default image
    public string? ProfileImage { get; set; }

    // the secret part of the join link; null while the link is off
    public string? JoinCode { get; set; }

    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }

    public List<TeamMember> Members { get; set; } = [];
}

// A membership; leaving sets DeletedAt and joining again makes a new row, so the rows are the team's history.
public class TeamMember : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public TeamRole Role { get; set; }

    // may sign the team up for quiz editions; always true for the owner
    public bool CanApply { get; set; }

    // CreatedAt is when they joined, DeletedAt when they left or were removed
    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }
}

public enum TeamRole : short
{
    // exactly one per team
    Owner = 1,
    Member = 2
}

// An invitation from the team's owner, or an application from a user who wants in. At most one is open
// per team and user, whichever way it goes; answered, cancelled and expired ones stay as history.
public class TeamRequest
{
    public int Id { get; set; }

    public int TeamId { get; set; }
    public Team Team { get; set; } = null!;

    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public TeamRequestKind Kind { get; set; }

    // the owner who sent an invitation; null for applications
    public int? InvitedById { get; set; }
    public AppUser? InvitedBy { get; set; }

    public InvitationStatus Status { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RespondedAt { get; set; }
}

public enum TeamRequestKind : short
{
    // the owner asks the user; the user answers
    Invitation = 1,
    // the user asks the team; the owner answers
    Application = 2
}
