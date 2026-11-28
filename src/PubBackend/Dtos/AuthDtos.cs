using System.ComponentModel.DataAnnotations;
using PubBackend.Common;

namespace PubBackend.Dtos;

public sealed class RegisterRequest
{
    [Required, RegularExpression(ValidationRules.Username, ErrorMessage = ValidationRules.UsernameMessage)]
    public string Username { get; set; } = null!;

    [Required, EmailAddress, StringLength(ValidationRules.EmailMaxLength)]
    public string Email { get; set; } = null!;

    [Required, RegularExpression(ValidationRules.Password, ErrorMessage = ValidationRules.PasswordMessage)]
    public string Password { get; set; } = null!;

    [Required, StringLength(ValidationRules.PersonNameMaxLength)]
    [RegularExpression(ValidationRules.PersonName, ErrorMessage = ValidationRules.PersonNameMessage)]
    public string FirstName { get; set; } = null!;

    [Required, StringLength(ValidationRules.PersonNameMaxLength)]
    [RegularExpression(ValidationRules.PersonName, ErrorMessage = ValidationRules.PersonNameMessage)]
    public string LastName { get; set; } = null!;
}

public sealed class LoginRequest
{
    // username or email
    [Required, StringLength(ValidationRules.EmailMaxLength)]
    public string Identifier { get; set; } = null!;

    [Required, StringLength(128)]
    public string Password { get; set; } = null!;
}

public sealed class GoogleSignInRequest
{
    [Required]
    public string IdToken { get; set; } = null!;

    // only needed the first time, when the account is created; the frontend asks for it
    // after a "username_required" response
    [RegularExpression(ValidationRules.Username, ErrorMessage = ValidationRules.UsernameMessage)]
    public string? Username { get; set; }
}

public sealed class GoogleLinkRequest
{
    [Required]
    public string IdToken { get; set; } = null!;
}

public sealed class ChangePasswordRequest
{
    // required when the account has a password; a Google-only account sets its first password without it
    [StringLength(128)]
    public string? CurrentPassword { get; set; }

    [Required, RegularExpression(ValidationRules.Password, ErrorMessage = ValidationRules.PasswordMessage)]
    public string NewPassword { get; set; } = null!;
}

public sealed class ChangeEmailRequest
{
    [Required, StringLength(128)]
    public string Password { get; set; } = null!;

    [Required, EmailAddress, StringLength(ValidationRules.EmailMaxLength)]
    public string NewEmail { get; set; } = null!;
}

public sealed record AccessTokenResponse(string AccessToken, DateTimeOffset ExpiresAt);
