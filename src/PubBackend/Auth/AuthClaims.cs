using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using PubBackend.Common;

namespace PubBackend.Auth;

public static class AuthClaims
{
    public const string Role = "role";
    public const string AdminRole = "admin";
}

public static class ClaimsPrincipalExtensions
{
    public static int GetUserId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id)
            ? id
            : throw new UnauthorizedException();

    public static Guid GetSessionId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sid), out var id)
            ? id
            : throw new UnauthorizedException();
}
