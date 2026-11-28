using System.ComponentModel.DataAnnotations;
using PubBackend.Common;

namespace PubBackend.Dtos;

// what anyone may see about a user: no email, no real name
public sealed record UserBriefDto(int Id, string Username, int Rating, string? ProfileImage);

// the logged in user's own account
public sealed record CurrentUserDto(
    int Id,
    string Username,
    string Email,
    string FirstName,
    string LastName,
    int Rating,
    string? ProfileImage,
    bool IsAdmin,
    bool HasPassword,
    bool GoogleLinked,
    DateTime CreatedAt);

public sealed class UpdateProfileRequest
{
    [Required, RegularExpression(ValidationRules.Username, ErrorMessage = ValidationRules.UsernameMessage)]
    public string Username { get; set; } = null!;

    [Required, StringLength(ValidationRules.PersonNameMaxLength)]
    [RegularExpression(ValidationRules.PersonName, ErrorMessage = ValidationRules.PersonNameMessage)]
    public string FirstName { get; set; } = null!;

    [Required, StringLength(ValidationRules.PersonNameMaxLength)]
    [RegularExpression(ValidationRules.PersonName, ErrorMessage = ValidationRules.PersonNameMessage)]
    public string LastName { get; set; } = null!;
}

public sealed class DeleteAccountRequest
{
    // required when the account has a password
    [StringLength(128)]
    public string? Password { get; set; }
}

public enum UserSort
{
    Rating,
    Username,
    Newest
}
