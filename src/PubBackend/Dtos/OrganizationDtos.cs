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
    DateTime ExpiresAt);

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
}

public sealed class ChangeRoleRequest
{
    // Admin or Host; the owner changes through a transfer
    [Required]
    public OrganizationRole? Role { get; set; }
}

public sealed class TransferOwnershipRequest
{
    [Required]
    public int? UserId { get; set; }
}
