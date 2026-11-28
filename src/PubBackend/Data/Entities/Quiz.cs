namespace PubBackend.Data.Entities;

// A quiz an organization runs, e.g. a weekly pub quiz. Its editions (each night it is held) come later.
public class Quiz : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    public int OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    // citext: unique inside the organization regardless of letter case, among quizzes that are not deleted
    public string Name { get; set; } = null!;

    // null means the frontend shows its default image
    public string? ProfileImage { get; set; }

    // the quiz's own rating, moved by the ratings of its editions
    public int Rating { get; set; } = 1000;

    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }

    public List<QuizCategoryLink> Categories { get; set; } = [];

    // where the quiz is usually held
    public List<QuizLocation> Locations { get; set; } = [];

    public List<QuizHost> Hosts { get; set; } = [];
}

// Quiz topics as a tree: a category can have subcategories, which can have their own.
// Managed in the admin app; organizers pick from them.
public class QuizCategory : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    // citext: unique among the categories with the same parent, regardless of letter case
    public string Name { get; set; } = null!;

    public int? ParentId { get; set; }
    public QuizCategory? Parent { get; set; }

    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }
}

// A category of a quiz. Taking it off the quiz sets DeletedAt, so the rows are the quiz's history.
public class QuizCategoryLink : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    public int QuizId { get; set; }
    public Quiz Quiz { get; set; } = null!;

    public int CategoryId { get; set; }
    public QuizCategory Category { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }
}

// A place where a quiz is held. Taking it off the quiz sets DeletedAt, so the rows are the quiz's history.
public class QuizLocation : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    public int QuizId { get; set; }
    public Quiz Quiz { get; set; } = null!;

    public int LocationId { get; set; }
    public Location Location { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }
}

// What one host may do with one quiz. Owners and admins need no row: they may do everything
// with every quiz of their organization. Nothing is allowed unless the owner or an admin switched it on.
public class QuizHost : IAudited, ISoftDeletable
{
    public int Id { get; set; }

    // part of both foreign keys, so the quiz and the membership are of the same organization
    public int OrganizationId { get; set; }

    public int QuizId { get; set; }
    public Quiz Quiz { get; set; } = null!;

    public int MemberId { get; set; }
    public OrganizationMember Member { get; set; } = null!;

    // create and edit editions (deleting them is for owners and admins), write questions, handle team applications
    public bool ManageEditions { get; set; }
    public bool ManageQuestions { get; set; }
    public bool ManageApplications { get; set; }

    public DateTime CreatedAt { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }
}

// a quiz a host invitation assigns, with what the host may do in it once they accept
public class OrganizationInvitationQuiz
{
    public int InvitationId { get; set; }
    public OrganizationInvitation Invitation { get; set; } = null!;

    // part of both foreign keys, so only quizzes of the inviting organization can be assigned
    public int OrganizationId { get; set; }

    public int QuizId { get; set; }
    public Quiz Quiz { get; set; } = null!;

    public bool ManageEditions { get; set; }
    public bool ManageQuestions { get; set; }
    public bool ManageApplications { get; set; }
}
