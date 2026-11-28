using Google.Apis.Auth;
using Microsoft.Extensions.Options;
using PubBackend.Common;

namespace PubBackend.Auth;

public sealed record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? GivenName, string? FamilyName);

public interface IGoogleTokenValidator
{
    Task<GoogleIdentity> ValidateAsync(string idToken);
}

// The frontend signs in with Google Identity Services and sends the ID token here.
// It is only trusted after its signature, issuer, expiry and audience (our client ids) check out.
public sealed class GoogleTokenValidator : IGoogleTokenValidator
{
    private readonly IOptions<AuthOptions> _options;
    private readonly Func<string, GoogleJsonWebSignature.ValidationSettings, Task<GoogleJsonWebSignature.Payload>> _validate;

    public GoogleTokenValidator(IOptions<AuthOptions> options)
        : this(options, GoogleJsonWebSignature.ValidateAsync)
    {
    }

    // tests pass a fake, a real Google token can not be made without Google's keys
    internal GoogleTokenValidator(
        IOptions<AuthOptions> options,
        Func<string, GoogleJsonWebSignature.ValidationSettings, Task<GoogleJsonWebSignature.Payload>> validate)
    {
        _options = options;
        _validate = validate;
    }

    public async Task<GoogleIdentity> ValidateAsync(string idToken)
    {
        var clientIds = _options.Value.GoogleClientIds;
        if (clientIds.Length == 0)
            throw new BadRequestException("Google login is not configured.", "google_not_configured");

        try
        {
            var payload = await _validate(idToken, new GoogleJsonWebSignature.ValidationSettings { Audience = clientIds });

            return new GoogleIdentity(payload.Subject, payload.Email, payload.EmailVerified,
                payload.GivenName, payload.FamilyName);
        }
        catch (InvalidJwtException)
        {
            throw new UnauthorizedException("Invalid Google token.", "invalid_google_token");
        }
    }
}
