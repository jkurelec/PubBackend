using PubBackend.Auth;

namespace PubBackend.Data.Entities;

// One refresh token. Every refresh replaces the token with a new row in the same family,
// so a family is one login on one device and its id is the "sid" claim of the access tokens.
public class UserSession
{
    public long Id { get; set; }

    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;

    // the refresh token only works for the app it was issued to
    public ClientApp App { get; set; }

    public Guid FamilyId { get; set; }

    // SHA-256 of the token, the token itself is never stored
    public byte[] TokenHash { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    // set when the token was replaced by a refresh or the session was logged out
    public DateTime? RevokedAt { get; set; }

    // the token that replaced this one; presenting a replaced token again means it was stolen
    public long? ReplacedById { get; set; }
    public UserSession? ReplacedBy { get; set; }

    // Postgres xmin, so two refreshes of the same token can not both rotate it
    public uint Version { get; set; }
}
