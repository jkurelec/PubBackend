using System.Net;
using PubBackend.Auth;
using PubBackend.Dtos;
using PubBackend.Tests.Infrastructure;

namespace PubBackend.Tests.Auth;

public class GoogleTests(PubApiFactory api) : IClassFixture<PubApiFactory>
{
    private Task<HttpResponseMessage> SignIn(ApiClient client, string idToken, string? username = null) =>
        client.Auth("/auth/google", new GoogleSignInRequest { IdToken = idToken, Username = username });

    [Fact]
    public async Task A_new_Google_user_picks_a_username_then_gets_an_account()
    {
        var token = api.Google.Token();
        var client = api.Client();

        await SignIn(client, token).Expect(HttpStatusCode.BadRequest, "username_required");
        await SignIn(client, token, "Deleted_x").Expect(HttpStatusCode.BadRequest, "username_reserved");

        var username = Unique.Name();
        await SignIn(client, token, username).Expect(HttpStatusCode.OK);

        var me = await (await client.Get("/users/me").Expect(HttpStatusCode.OK)).Read<CurrentUserDto>();
        Assert.Equal(username, me.Username);
        Assert.Equal("Ivana", me.FirstName);
        Assert.Equal("Horvat", me.LastName);
        Assert.False(me.HasPassword);
        Assert.True(me.GoogleLinked);

        // next time no username is needed
        await SignIn(api.Client(ClientApp.Organizer), token).Expect(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Google_names_are_cut_to_fit_and_may_be_missing()
    {
        var client = api.Client();
        var token = api.Google.Token(given: new string('A', 60), family: null);

        await SignIn(client, token, Unique.Name()).Expect(HttpStatusCode.OK);

        var me = await (await client.Get("/users/me")).Read<CurrentUserDto>();
        Assert.Equal(new string('A', 50), me.FirstName);
        Assert.Equal("", me.LastName);
    }

    [Fact]
    public async Task Google_sign_in_never_takes_over_an_existing_account()
    {
        var user = await api.RegisterAsync();
        await SignIn(api.Client(), api.Google.Token(email: user.Email.ToUpperInvariant()), Unique.Name())
            .Expect(HttpStatusCode.Conflict, "account_exists_link_required");
    }

    [Fact]
    public async Task Unverified_Google_emails_are_refused() =>
        await SignIn(api.Client(), api.Google.Token(verified: false), Unique.Name())
            .Expect(HttpStatusCode.BadRequest, "google_email_unverified");

    [Fact]
    public async Task Google_username_must_be_free()
    {
        var user = await api.RegisterAsync();
        await SignIn(api.Client(), api.Google.Token(), user.Username).Expect(HttpStatusCode.Conflict, "username_taken");
    }

    [Fact]
    public async Task Invalid_Google_tokens_are_refused() =>
        await SignIn(api.Client(), "forged").Expect(HttpStatusCode.Unauthorized, "invalid_google_token");

    [Fact]
    public async Task No_accounts_are_created_from_the_admin_app() =>
        await SignIn(api.Client(ClientApp.Admin), api.Google.Token(), Unique.Name())
            .Expect(HttpStatusCode.Forbidden, "admin_registration");

    [Fact]
    public async Task A_linked_non_admin_can_not_use_the_admin_app()
    {
        var token = api.Google.Token();
        await SignIn(api.Client(), token, Unique.Name()).Expect(HttpStatusCode.OK);

        await SignIn(api.Client(ClientApp.Admin), token).Expect(HttpStatusCode.Forbidden, "not_admin");
    }

    [Fact]
    public async Task Link_then_sign_in_with_Google_then_unlink()
    {
        var user = await api.RegisterAsync();
        var token = api.Google.Token(email: user.Email);

        await user.Client.Post("/auth/google/link", new GoogleLinkRequest { IdToken = token }).Expect(HttpStatusCode.NoContent);
        // linking the same account again changes nothing
        await user.Client.Post("/auth/google/link", new GoogleLinkRequest { IdToken = token }).Expect(HttpStatusCode.NoContent);

        await SignIn(api.Client(), token).Expect(HttpStatusCode.OK);

        await user.Client.Delete("/auth/google/link").Expect(HttpStatusCode.NoContent);
        await SignIn(api.Client(), token).Expect(HttpStatusCode.Conflict, "account_exists_link_required");
    }

    [Fact]
    public async Task A_Google_account_links_to_one_user_only()
    {
        var token = api.Google.Token();
        await SignIn(api.Client(), token, Unique.Name()).Expect(HttpStatusCode.OK);

        var user = await api.RegisterAsync();
        await user.Client.Post("/auth/google/link", new GoogleLinkRequest { IdToken = token })
            .Expect(HttpStatusCode.Conflict, "google_linked_elsewhere");
    }

    [Fact]
    public async Task A_user_links_one_Google_account_only()
    {
        var user = await api.RegisterAsync();
        await user.Client.Post("/auth/google/link", new GoogleLinkRequest { IdToken = api.Google.Token() }).Expect(HttpStatusCode.NoContent);
        await user.Client.Post("/auth/google/link", new GoogleLinkRequest { IdToken = api.Google.Token() })
            .Expect(HttpStatusCode.Conflict, "google_already_linked");
    }

    [Fact]
    public async Task A_Google_only_user_must_set_a_password_before_unlinking_or_changing_email()
    {
        var client = api.Client();
        await SignIn(client, api.Google.Token(), Unique.Name()).Expect(HttpStatusCode.OK);

        await client.Delete("/auth/google/link").Expect(HttpStatusCode.BadRequest, "password_required");
        await client.Post("/auth/change-email", new ChangeEmailRequest { Password = "Whatever#1", NewEmail = $"{Unique.Name()}@x.com" })
            .Expect(HttpStatusCode.BadRequest, "password_required");

        // setting the first password needs no current one
        await client.Post("/auth/change-password", new ChangePasswordRequest { NewPassword = "Nova#Lozinka1" })
            .Expect(HttpStatusCode.NoContent);
        await client.Delete("/auth/google/link").Expect(HttpStatusCode.NoContent);
    }
}
