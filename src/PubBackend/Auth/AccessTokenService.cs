using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PubBackend.Data.Entities;

namespace PubBackend.Auth;

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

public sealed class AccessTokenService(IOptions<AuthOptions> options, TimeProvider time)
{
    private readonly JsonWebTokenHandler _handler = new();

    public AccessToken Create(AppUser user, ClientApp app, Guid sessionId)
    {
        var auth = options.Value;
        var appOptions = auth.For(app);
        var now = time.GetUtcNow();
        var expires = now.AddMinutes(appOptions.AccessTokenMinutes);

        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
            [JwtRegisteredClaimNames.Name] = user.Username,
            [JwtRegisteredClaimNames.Sid] = sessionId.ToString(),
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString()
        };

        // admin powers only exist in tokens of the admin app
        if (app == ClientApp.Admin && user.IsAdmin)
            claims[AuthClaims.Role] = AuthClaims.AdminRole;

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = auth.Issuer,
            Audience = appOptions.Audience,
            Claims = claims,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(auth.SigningKeyBytes()), SecurityAlgorithms.HmacSha256)
        });

        return new AccessToken(token, expires);
    }
}
