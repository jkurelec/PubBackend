using System.ComponentModel.DataAnnotations;
using PubBackend.Data.Entities;

namespace PubBackend.Dtos;

public sealed record TeamBriefDto(int Id, string Name, string? ProfileImage, int MemberCount);

public sealed record TeamDto(
    int Id,
    string Name,
    string? ProfileImage,
    IReadOnlyList<TeamMemberDto> Members,
    DateTime CreatedAt);

// owner first; CanApply: may sign the team up for quiz editions
public sealed record TeamMemberDto(UserBriefDto User, TeamRole Role, bool CanApply, DateTime JoinedAt);

// a team the logged in user is in, with their place in it
public sealed record MyTeamDto(int Id, string Name, string? ProfileImage, TeamRole Role, bool CanApply);

public sealed record TeamRequestDto(
    int Id,
    TeamRequestKind Kind,
    int TeamId,
    string TeamName,
    UserBriefDto User,
    InvitationStatus Status,
    DateTime CreatedAt,
    DateTime ExpiresAt);

// Code is the secret part of the join link, null while the link is off
public sealed record JoinLinkDto(string? Code);

public sealed class TeamNameRequest
{
    [Required, StringLength(60, MinimumLength = 2)]
    public string Name { get; set; } = null!;
}

public sealed class TeamUserRequest
{
    [Required]
    public int? UserId { get; set; }
}

public sealed class TeamMemberRequest
{
    [Required]
    public bool? CanApply { get; set; }
}
