namespace PubBackend.Auth;

public sealed class AuthOptions
{
    public const string Section = "Auth";

    public string Issuer { get; set; } = "pub-backend";

    // base64 of at least 32 random bytes; a secret, so it comes from user-secrets or an environment variable
    public string SigningKey { get; set; } = "";

    public Dictionary<ClientApp, AppAuthOptions> Apps { get; set; } = [];

    // OAuth client ids of the frontends; Google ID tokens must be issued to one of them
    public string[] GoogleClientIds { get; set; } = [];

    public AppAuthOptions For(ClientApp app) =>
        Apps.TryGetValue(app, out var options)
            ? options
            : throw new InvalidOperationException($"Auth:Apps:{app} is not configured.");

    public byte[] SigningKeyBytes()
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(SigningKey);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Auth:SigningKey must be base64.");
        }

        return key.Length >= 32
            ? key
            : throw new InvalidOperationException("Auth:SigningKey must be at least 32 bytes.");
    }
}

public sealed class AppAuthOptions
{
    public string Audience { get; set; } = "";
    public int AccessTokenMinutes { get; set; }
    public int RefreshTokenDays { get; set; }
}
