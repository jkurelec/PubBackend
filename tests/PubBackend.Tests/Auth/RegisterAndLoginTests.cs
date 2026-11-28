using System.Net;
using Microsoft.AspNetCore.Identity;
using PubBackend.Auth;
using PubBackend.Dtos;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Auth;

public class RegisterAndLoginTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    [Fact]
    public async Task Register_logs_in_with_token_and_app_cookie()
    {
        var client = api.Client(ClientApp.Organizer);
        var response = await client.Auth("/auth/register", TestUsers.NewRegistration()).Expect(HttpStatusCode.OK);

        var cookie = response.SetCookie(RefreshCookie.Name(ClientApp.Organizer));
        Assert.NotNull(cookie);
        Assert.Contains("path=/auth", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=none", cookie);

        var claims = TestUsers.Claims(client.AccessToken!);
        Assert.Equal("pub-organizer", claims["aud"].GetString());
        Assert.Equal("pub-backend", claims["iss"].GetString());
        foreach (var claim in new[] { "sub", "name", "sid", "jti", "exp", "iat", "nbf" })
            Assert.True(claims.ContainsKey(claim), claim);
        foreach (var claim in new[] { "email", "role", "teamId" })
            Assert.False(claims.ContainsKey(claim), claim);
    }

    [Fact]
    public async Task Register_accepts_croatian_and_compound_names()
    {
        var registration = TestUsers.NewRegistration();
        registration.FirstName = "Đurđa";
        registration.LastName = "O'Neil Šimić-Ćosić";
        await api.Client().Auth("/auth/register", registration).Expect(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("has space")]
    [InlineData("toolongusername_12345")]
    public async Task Register_rejects_bad_usernames(string username) =>
        await api.Client().Post("/auth/register", TestUsers.NewRegistration(username)).Expect(HttpStatusCode.BadRequest);

    [Theory]
    [InlineData("Sh#1a")]
    [InlineData("nouppercase#1")]
    [InlineData("NOLOWERCASE#1")]
    [InlineData("NoDigits#here")]
    [InlineData("NoSymbol123")]
    public async Task Register_rejects_weak_passwords(string password)
    {
        var registration = TestUsers.NewRegistration();
        registration.Password = password;
        await api.Client().Post("/auth/register", registration).Expect(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_rejects_taken_username_in_any_case()
    {
        var user = await api.RegisterAsync();
        await api.Client().Post("/auth/register", TestUsers.NewRegistration(user.Username.ToUpperInvariant()))
            .Expect(HttpStatusCode.Conflict, "username_taken");
    }

    [Fact]
    public async Task Register_rejects_taken_email_in_any_case()
    {
        var user = await api.RegisterAsync();
        var registration = TestUsers.NewRegistration();
        registration.Email = user.Email.ToLowerInvariant();
        await api.Client().Post("/auth/register", registration).Expect(HttpStatusCode.Conflict, "email_taken");
    }

    [Fact]
    public async Task Register_rejects_the_deleted_prefix() =>
        await api.Client().Post("/auth/register", TestUsers.NewRegistration("Deleted_12"))
            .Expect(HttpStatusCode.BadRequest, "username_reserved");

    [Fact]
    public async Task Register_is_not_possible_in_the_admin_app() =>
        await api.Client(ClientApp.Admin).Post("/auth/register", TestUsers.NewRegistration())
            .Expect(HttpStatusCode.Forbidden, "admin_registration");

    [Theory]
    [InlineData(null)]
    [InlineData("web")]
    [InlineData("1")]
    public async Task Requests_need_a_known_client_app(string? header)
    {
        var client = api.Client(app: null);
        if (header is not null)
            client.Http.DefaultRequestHeaders.Add(ClientAppHeader.Name, header);
        await client.Post("/auth/register", TestUsers.NewRegistration()).Expect(HttpStatusCode.BadRequest, "invalid_client_app");
    }

    [Fact]
    public async Task Login_with_username_or_email_in_any_case()
    {
        var user = await api.RegisterAsync();

        await api.Client().Auth("/auth/login", new LoginRequest { Identifier = user.Username.ToUpperInvariant(), Password = user.Password })
            .Expect(HttpStatusCode.OK);
        await api.Client().Auth("/auth/login", new LoginRequest { Identifier = $"  {user.Email.ToUpperInvariant()} ", Password = user.Password })
            .Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Login_failures_look_the_same()
    {
        var user = await api.RegisterAsync();
        var googleOnly = await TestUsers.InsertAsync(password: null);

        await api.Client().Post("/auth/login", new LoginRequest { Identifier = user.Username, Password = "Wrong#123" })
            .Expect(HttpStatusCode.Unauthorized, "invalid_credentials");
        await api.Client().Post("/auth/login", new LoginRequest { Identifier = Unique.Name(), Password = "Wrong#123" })
            .Expect(HttpStatusCode.Unauthorized, "invalid_credentials");
        await api.Client().Post("/auth/login", new LoginRequest { Identifier = Unique.Name(), Password = "Wrong#123" })
            .Expect(HttpStatusCode.Unauthorized, "invalid_credentials");
        await api.Client().Post("/auth/login", new LoginRequest { Identifier = googleOnly.Username, Password = "Wrong#123" })
            .Expect(HttpStatusCode.Unauthorized, "invalid_credentials");
    }

    [Fact]
    public async Task Login_upgrades_an_old_password_hash()
    {
        var user = await TestUsers.InsertAsync(iterations: 10_000);

        await api.Client().Auth("/auth/login", new LoginRequest { Identifier = user.Username, Password = TestUsers.Password })
            .Expect(HttpStatusCode.OK);

        var stored = await TestUsers.LoadAsync(user.Id);
        Assert.NotEqual(user.PasswordHash, stored.PasswordHash);
        Assert.Equal(PasswordVerificationResult.Success,
            api.Service<IPasswordHasher<Data.Entities.AppUser>>().VerifyHashedPassword(stored, stored.PasswordHash!, TestUsers.Password));
    }

    [Fact]
    public async Task Admin_app_is_only_for_admins()
    {
        var user = await api.RegisterAsync();
        await api.Client(ClientApp.Admin).Post("/auth/login", new LoginRequest { Identifier = user.Username, Password = user.Password })
            .Expect(HttpStatusCode.Forbidden, "not_admin");

        var admin = await TestUsers.InsertAsync(u => u.IsAdmin = true);
        var client = api.Client(ClientApp.Admin);
        await client.Auth("/auth/login", new LoginRequest { Identifier = admin.Username, Password = TestUsers.Password })
            .Expect(HttpStatusCode.OK);

        var claims = TestUsers.Claims(client.AccessToken!);
        Assert.Equal("pub-admin", claims["aud"].GetString());
        Assert.Equal("admin", claims["role"].GetString());
    }

    [Fact]
    public async Task Admin_token_of_an_admin_in_another_app_has_no_admin_role()
    {
        var admin = await TestUsers.InsertAsync(u => u.IsAdmin = true);
        var client = api.Client(ClientApp.Organizer);
        await client.Auth("/auth/login", new LoginRequest { Identifier = admin.Username, Password = TestUsers.Password })
            .Expect(HttpStatusCode.OK);

        Assert.False(TestUsers.Claims(client.AccessToken!).ContainsKey("role"));
    }
}
