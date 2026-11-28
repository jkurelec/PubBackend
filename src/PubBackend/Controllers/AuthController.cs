using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Dtos;
using PubBackend.Services;

namespace PubBackend.Controllers;

// Every request says which app it comes from in the X-Client-App header. The refresh token
// lives in an HttpOnly cookie of that app, the access token is returned in the body.
[ApiController]
[Route("auth")]
public sealed class AuthController(AuthService auth, SessionService sessions, AccessTokenService tokens) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<AccessTokenResponse> Register(RegisterRequest request, CancellationToken ct)
    {
        var app = ClientAppHeader.Read(Request);
        return SignIn(await auth.RegisterAsync(request, app, ct), app);
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<AccessTokenResponse> Login(LoginRequest request, CancellationToken ct)
    {
        var app = ClientAppHeader.Read(Request);
        return SignIn(await auth.LoginAsync(request, app, ct), app);
    }

    [AllowAnonymous]
    [HttpPost("google")]
    public async Task<AccessTokenResponse> Google(GoogleSignInRequest request, CancellationToken ct)
    {
        var app = ClientAppHeader.Read(Request);
        return SignIn(await auth.GoogleSignInAsync(request, app, ct), app);
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<AccessTokenResponse>> Refresh(CancellationToken ct)
    {
        var app = ClientAppHeader.Read(Request);
        var token = RefreshCookie.Read(Request, app)
            ?? throw new UnauthorizedException("Not logged in.", "invalid_refresh_token");

        RefreshResult result;
        try
        {
            result = await sessions.RefreshAsync(token, app, ct);
        }
        catch (UnauthorizedException ex)
        {
            // answered here and not by the exception handler, which would drop the cookie deletion
            RefreshCookie.Clear(Response, app);
            return Problem(title: ex.Message, statusCode: ex.StatusCode,
                extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
        }

        if (result.NewToken is not null)
            RefreshCookie.Set(Response, app, result.NewToken.Token, result.NewToken.ExpiresAt);

        var access = tokens.Create(result.User, app, result.FamilyId);
        return new AccessTokenResponse(access.Token, access.ExpiresAt);
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<NoContentResult> Logout(CancellationToken ct)
    {
        var app = ClientAppHeader.Read(Request);

        if (RefreshCookie.Read(Request, app) is { } token)
            await sessions.EndAsync(token, app, ct);

        RefreshCookie.Clear(Response, app);
        return NoContent();
    }

    [HttpPost("change-password")]
    public async Task<NoContentResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await auth.ChangePasswordAsync(User.GetUserId(), User.GetSessionId(), request, ct);
        return NoContent();
    }

    [HttpPost("change-email")]
    public async Task<NoContentResult> ChangeEmail(ChangeEmailRequest request, CancellationToken ct)
    {
        await auth.ChangeEmailAsync(User.GetUserId(), User.GetSessionId(), request, ct);
        return NoContent();
    }

    [HttpPost("google/link")]
    public async Task<NoContentResult> LinkGoogle(GoogleLinkRequest request, CancellationToken ct)
    {
        await auth.LinkGoogleAsync(User.GetUserId(), request.IdToken, ct);
        return NoContent();
    }

    [HttpDelete("google/link")]
    public async Task<NoContentResult> UnlinkGoogle(CancellationToken ct)
    {
        await auth.UnlinkGoogleAsync(User.GetUserId(), ct);
        return NoContent();
    }

    private AccessTokenResponse SignIn(AuthResult result, ClientApp app)
    {
        RefreshCookie.Set(Response, app, result.RefreshToken.Token, result.RefreshToken.ExpiresAt);
        var access = tokens.Create(result.User, app, result.RefreshToken.FamilyId);
        return new AccessTokenResponse(access.Token, access.ExpiresAt);
    }
}
