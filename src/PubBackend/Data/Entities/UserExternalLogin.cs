namespace PubBackend.Data.Entities;

// A linked external account, e.g. Google. A user has at most one per provider.
public class UserExternalLogin
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public string Provider { get; set; } = null!;

    // the provider's stable id for the account ("sub" for Google), not the email, which can change
    public string ProviderUserId { get; set; } = null!;

    // the email the provider reported when the account was linked, for display only
    public string? Email { get; set; }

    public DateTime LinkedAt { get; set; }
}

public static class ExternalLoginProviders
{
    public const string Google = "google";
}
