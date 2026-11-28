using System.ComponentModel.DataAnnotations;
using PubBackend.Data.Entities;

namespace PubBackend.Dtos;

public sealed record OrganizationDto(
    int Id,
    string Name,
    string? ProfileImage,
    UserBriefDto Owner,
    int MemberCount,
    DateTime CreatedAt);

public sealed record OrganizationBriefDto(int Id, string Name, string? ProfileImage);

// an organization the logged in user belongs to, with their role in it
public sealed record MyOrganizationDto(int Id, string Name, string? ProfileImage, OrganizationRole Role);

public sealed record MemberDto(UserBriefDto User, OrganizationRole Role, DateTime JoinedAt);

public sealed record InvitationDto(
    int Id,
    int OrganizationId,
    string OrganizationName,
    UserBriefDto User,
    UserBriefDto? InvitedBy,
    OrganizationRole Role,
    InvitationStatus Status,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    IReadOnlyList<InvitationQuizDto> Quizzes);

// a quiz a host invitation assigns, with what the host may do in it
public sealed record InvitationQuizDto(int QuizId, string QuizName, QuizPermissionsDto Permissions);

public sealed class OrganizationNameRequest
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = null!;
}

public sealed class InviteMemberRequest
{
    [Required]
    public int? UserId { get; set; }

    // Admin or Host
    [Required]
    public OrganizationRole? Role { get; set; }

    // a host gets at least one quiz of the organization, an admin none (admins may do everything)
    [MaxLength(100)]
    public List<QuizAssignmentRequest> Quizzes { get; set; } = [];
}

public sealed class ChangeRoleRequest
{
    // Admin or Host; the owner changes through a transfer
    [Required]
    public OrganizationRole? Role { get; set; }

    // when an admin becomes a host: the quizzes they host, at least one
    [MaxLength(100)]
    public List<QuizAssignmentRequest> Quizzes { get; set; } = [];
}

// a quiz for a host and what they may do in it; whatever is not switched on is not allowed
public sealed class QuizAssignmentRequest
{
    [Required]
    public int? QuizId { get; set; }

    public bool ManageEditions { get; set; }
    public bool ManageQuestions { get; set; }
    public bool ManageApplications { get; set; }
}

public sealed class TransferOwnershipRequest
{
    [Required]
    public int? UserId { get; set; }
}
