namespace PubBackend.Data.Entities;

public class AppUser
{
    public int Id { get; set; }

    // citext: unique regardless of letter case
    public string Username { get; set; } = null!;
    public string Email { get; set; } = null!;

    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";

    // null for accounts that only sign in with an external provider, and for deleted accounts
    public string? PasswordHash { get; set; }

    // organizer access is not a role: it comes from owning or hosting in an organization
    public bool IsAdmin { get; set; }

    public int Rating { get; set; } = 1000;

    // null means the frontend shows its default image
    public string? ProfileImage { get; set; }

    public DateTime CreatedAt { get; set; }

    // a deleted account is anonymized, not removed, so results and history stay valid
    public DateTime? DeletedAt { get; set; }

    public List<UserSession> Sessions { get; set; } = [];
    public List<UserExternalLogin> ExternalLogins { get; set; } = [];
}
