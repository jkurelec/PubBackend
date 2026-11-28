using System.Security.Claims;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using PubBackend.Auth;
using PubBackend.Common;
using PubBackend.Data.Entities;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Auth;

public class AuthUnitTests
{
    private static AuthOptions Options(params string[] googleClientIds) => new()
    {
        SigningKey = PubApiFactory.SigningKey,
        GoogleClientIds = googleClientIds,
        Apps =
        {
            [ClientApp.Attendee] = new() { Audience = "att", AccessTokenMinutes = 15, RefreshTokenDays = 30 },
            [ClientApp.Organizer] = new() { Audience = "org", AccessTokenMinutes = 5, RefreshTokenDays = 7 },
            [ClientApp.Admin] = new() { Audience = "adm", AccessTokenMinutes = 1, RefreshTokenDays = 1 }
        }
    };

    [Fact]
    public void Options_for_a_missing_app_throw()
    {
        var options = new AuthOptions();
        var ex = Assert.Throws<InvalidOperationException>(() => options.For(ClientApp.Organizer));
        Assert.Contains("Auth:Apps:Organizer", ex.Message);
    }

    [Theory]
    [InlineData("not base64!", "must be base64")]
    [InlineData("c2hvcnQ=", "at least 32 bytes")]
    public void Signing_key_must_be_long_base64(string key, string message)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new AuthOptions { SigningKey = key }.SigningKeyBytes());
        Assert.Contains(message, ex.Message);
    }

    [Theory]
    [InlineData(ClientApp.Attendee, "att", null, true)]
    [InlineData(ClientApp.Attendee, "org", null, false)]
    [InlineData(ClientApp.Organizer, "org", null, true)]
    [InlineData(ClientApp.Admin, "adm", "admin", true)]
    [InlineData(ClientApp.Admin, "adm", null, false)]
    [InlineData(ClientApp.Admin, "att", "admin", false)]
    public async Task App_policy_needs_the_apps_audience_and_admin_role_for_admin(
        ClientApp app, string audience, string? role, bool allowed)
    {
        var claims = new List<Claim> { new("aud", audience) };
        if (role is not null)
            claims.Add(new Claim(AuthClaims.Role, role));

        var requirement = new ClientAppRequirement(app);
        var context = new AuthorizationHandlerContext([requirement], new ClaimsPrincipal(new ClaimsIdentity(claims, "test")), null);

        await new ClientAppHandler(Microsoft.Extensions.Options.Options.Create(Options())).HandleAsync(context);

        Assert.Equal(allowed, context.HasSucceeded);
    }

    [Fact]
    public void Require_app_attribute_names_its_policy() =>
        Assert.Equal("app:Organizer", new RequireAppAttribute(ClientApp.Organizer).Policy);

    [Fact]
    public void Admin_role_only_for_admins_in_the_admin_app()
    {
        var service = new AccessTokenService(Microsoft.Extensions.Options.Options.Create(Options()), new FakeTimeProvider());
        var sid = Guid.NewGuid();

        var notAdmin = TestUsers.Claims(service.Create(new AppUser { Id = 1, Username = "a" }, ClientApp.Admin, sid).Token);
        var admin = TestUsers.Claims(service.Create(new AppUser { Id = 1, Username = "a", IsAdmin = true }, ClientApp.Admin, sid).Token);
        var adminElsewhere = TestUsers.Claims(service.Create(new AppUser { Id = 1, Username = "a", IsAdmin = true }, ClientApp.Attendee, sid).Token);

        Assert.False(notAdmin.ContainsKey("role"));
        Assert.Equal("admin", admin["role"].GetString());
        Assert.False(adminElsewhere.ContainsKey("role"));
        Assert.Equal(sid.ToString(), admin["sid"].GetString());
    }

    [Fact]
    public void Access_token_expires_after_the_apps_minutes()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var token = new AccessTokenService(Microsoft.Extensions.Options.Options.Create(Options()), time)
            .Create(new AppUser { Id = 7, Username = "a" }, ClientApp.Organizer, Guid.NewGuid());

        Assert.Equal(time.GetUtcNow().AddMinutes(5), token.ExpiresAt);
        Assert.Equal(time.GetUtcNow().AddMinutes(5).ToUnixTimeSeconds(), TestUsers.Claims(token.Token)["exp"].GetInt64());
    }

    [Fact]
    public void Missing_claims_mean_not_logged_in()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());
        Assert.Throws<UnauthorizedException>(() => anonymous.GetUserId());
        Assert.Throws<UnauthorizedException>(() => anonymous.GetSessionId());
    }

    [Fact]
    public async Task Google_validator_needs_client_ids()
    {
        var validator = new GoogleTokenValidator(Microsoft.Extensions.Options.Options.Create(Options()));
        var ex = await Assert.ThrowsAsync<BadRequestException>(() => validator.ValidateAsync("x"));
        Assert.Equal("google_not_configured", ex.Code);
    }

    [Fact]
    public async Task Google_validator_refuses_a_malformed_token()
    {
        // the real Google validation, it rejects the token before it would need Google's keys
        var validator = new GoogleTokenValidator(Microsoft.Extensions.Options.Options.Create(Options("client")));
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() => validator.ValidateAsync("not-a-jwt"));
        Assert.Equal("invalid_google_token", ex.Code);
    }

    [Fact]
    public async Task Google_validator_checks_our_client_ids_and_maps_the_payload()
    {
        GoogleJsonWebSignature.ValidationSettings? settings = null;
        var validator = new GoogleTokenValidator(Microsoft.Extensions.Options.Options.Create(Options("web", "android")), (token, s) =>
        {
            settings = s;
            return Task.FromResult(new GoogleJsonWebSignature.Payload
            {
                Subject = "123", Email = "a@gmail.com", EmailVerified = true, GivenName = "Ana", FamilyName = "Kos"
            });
        });

        var identity = await validator.ValidateAsync("token");

        Assert.Equal(new GoogleIdentity("123", "a@gmail.com", true, "Ana", "Kos"), identity);
        Assert.Equal(["web", "android"], settings!.Audience);
    }
}
