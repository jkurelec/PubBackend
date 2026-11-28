using System.Net;
using PubBackend.Auth;
using PubBackend.Dtos;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Auth;

public class AccountSecurityTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    private async Task<ApiClient> LoginAsync(TestUser user, string password, ClientApp app = ClientApp.Attendee)
    {
        var client = api.Client(app);
        await client.Auth("/auth/login", new LoginRequest { Identifier = user.Username, Password = password })
            .Expect(HttpStatusCode.OK);
        return client;
    }

    [Fact]
    public async Task Change_password_needs_a_login() =>
        await api.Client().Post("/auth/change-password", new ChangePasswordRequest { NewPassword = "Nova#Lozinka1" })
            .Expect(HttpStatusCode.Unauthorized);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Wrong#123")]
    public async Task Change_password_needs_the_current_password(string? current)
    {
        var user = await api.RegisterAsync();
        await user.Client.Post("/auth/change-password",
                new ChangePasswordRequest { CurrentPassword = current, NewPassword = "Nova#Lozinka1" })
            .Expect(HttpStatusCode.BadRequest, "wrong_password");
    }

    [Fact]
    public async Task Change_password_ends_every_other_login()
    {
        var user = await api.RegisterAsync();
        var otherDevice = await LoginAsync(user, user.Password, ClientApp.Organizer);

        await user.Client.Post("/auth/change-password",
                new ChangePasswordRequest { CurrentPassword = user.Password, NewPassword = "Nova#Lozinka1" })
            .Expect(HttpStatusCode.NoContent);

        await otherDevice.Post("/auth/refresh").Expect(HttpStatusCode.Unauthorized);
        await user.Client.Auth("/auth/refresh").Expect(HttpStatusCode.OK);

        await api.Client().Post("/auth/login", new LoginRequest { Identifier = user.Username, Password = user.Password })
            .Expect(HttpStatusCode.Unauthorized, "invalid_credentials");
        await LoginAsync(user, "Nova#Lozinka1");
    }

    [Fact]
    public async Task Change_email_needs_the_password()
    {
        var user = await api.RegisterAsync();
        await user.Client.Post("/auth/change-email", new ChangeEmailRequest { Password = "Wrong#123", NewEmail = $"{Unique.Name()}@x.com" })
            .Expect(HttpStatusCode.BadRequest, "wrong_password");
    }

    [Fact]
    public async Task Change_email_to_a_taken_one_is_409()
    {
        var user = await api.RegisterAsync();
        var other = await api.RegisterAsync();
        await user.Client.Post("/auth/change-email", new ChangeEmailRequest { Password = user.Password, NewEmail = other.Email.ToUpperInvariant() })
            .Expect(HttpStatusCode.Conflict, "email_taken");
    }

    [Fact]
    public async Task Change_email_to_the_same_address_in_another_case_is_allowed()
    {
        var user = await api.RegisterAsync();
        await user.Client.Post("/auth/change-email", new ChangeEmailRequest { Password = user.Password, NewEmail = user.Email.ToLowerInvariant() })
            .Expect(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Change_email_ends_every_other_login()
    {
        var user = await api.RegisterAsync();
        var otherDevice = await LoginAsync(user, user.Password, ClientApp.Organizer);
        var newEmail = $"{Unique.Name()}@x.com";

        await user.Client.Post("/auth/change-email", new ChangeEmailRequest { Password = user.Password, NewEmail = $" {newEmail} " })
            .Expect(HttpStatusCode.NoContent);

        await otherDevice.Post("/auth/refresh").Expect(HttpStatusCode.Unauthorized);
        var me = await user.Client.Get("/users/me").Expect(HttpStatusCode.OK);
        Assert.Equal(newEmail, (await me.Read<CurrentUserDto>()).Email);
    }

    [Fact]
    public async Task An_access_token_outliving_its_deleted_account_is_refused()
    {
        var user = await api.RegisterAsync();
        await user.Client.Post("/users/me/delete", new DeleteAccountRequest { Password = user.Password }).Expect(HttpStatusCode.NoContent);

        await user.Client.Post("/auth/change-password",
                new ChangePasswordRequest { CurrentPassword = user.Password, NewPassword = "Nova#Lozinka1" })
            .Expect(HttpStatusCode.Unauthorized);
    }
}
